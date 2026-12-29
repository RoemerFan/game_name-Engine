import asyncio
import os
import re
import time
from pathlib import Path

import discord
from discord.ext import commands
from dotenv import load_dotenv

BASE_DIR = Path(__file__).resolve().parent
load_dotenv(BASE_DIR / ".env")

from ai.ai_manager import OrbitAI
from config import (
    BOT_NAME,
    BOT_PREFIX,
    BOT_STATUS,
    RESPOND_TO_MENTIONS,
    RESPOND_TO_TRIGGERS,
)

# --- Gesprächs- & Auto-Detect-Einstellungen ---
FOLLOWUP_SECONDS = 300  # 5 Minuten nach Markierung ohne erneutes @ weiterreden
AUTO_DETECT_AI = True  # True = Orbit entscheidet selbst, ob sie mitreden will
CHANNEL_COOLDOWN = 3.0  # Sekunden Mindestabstand pro Kanal (spart Rate-Limits)

STOP_PATTERNS = re.compile(
    r"\b(danke(\s+orbit)?|passt(\s+danke)?|alles\s+klar|schon\s+gut|ruhe|halt\s+die\s+klappe|tschüss|ciao|bis\s+später|stopp?)\b",
    re.IGNORECASE,
)

active_sessions: dict[tuple[int, int], float] = {}
last_bot_reply_at: dict[int, float] = {}

intents = discord.Intents.default()
intents.message_content = True

bot = commands.Bot(command_prefix=BOT_PREFIX, intents=intents)
orbit_ai = OrbitAI()


def _load_trigger_check():
    try:
        from personality import triggers

        for attr in ("matches_trigger", "should_trigger", "has_trigger"):
            if hasattr(triggers, attr):
                return getattr(triggers, attr)
    except ImportError:
        pass
    return None


def _load_reaction_handler():
    try:
        from personality import reactions

        for attr in ("handle_reactions", "apply_reactions", "react_to_message"):
            if hasattr(reactions, attr):
                return getattr(reactions, attr)
    except ImportError:
        pass
    return None


trigger_check = _load_trigger_check()
reaction_handler = _load_reaction_handler()


def _split_discord_message(text: str, limit: int = 2000) -> list[str]:
    return [text[i: i + limit] for i in range(0, len(text), limit)] or ["..."]


def _is_stop_message(text: str) -> bool:
    return bool(STOP_PATTERNS.search(text.strip()))


async def _should_join_conversation(message: discord.Message) -> bool:
    """Lässt Groq kurz entscheiden, ob Orbit gerade mitreden soll (JA/NEIN)."""
    client = getattr(getattr(orbit_ai, "groq_ai", None), "client", None)
    model = getattr(getattr(orbit_ai, "groq_ai", None), "model", None)
    if client is None or not model:
        return False

    if len(message.content.strip()) < 4:
        return False

    recent = []
    async for m in message.channel.history(limit=5):
        if m.id != message.id:
            recent.append(f"{m.author.display_name}: {m.content[:140]}")
    recent.reverse()

    prompt = (
            f"Du entscheidest, ob der Discord-Bot '{BOT_NAME}' (locker, hilfreich, nicht aufdringlich) "
            "auf die neueste Nachricht im Chat antworten soll.\n"
            "Antworte mit JA, wenn:\n"
            "- die Nachricht an den Bot gerichtet ist oder direkt an eine vorige Bot-Nachricht anknüpft,\n"
            "- eine Frage/ein Thema aufkommt, bei dem der Bot wirklich sinnvoll mitreden kann.\n"
            "Antworte mit NEIN, wenn:\n"
            "- zwei Menschen sich eindeutig privat/untereinander unterhalten,\n"
            "- es nur Smalltalk, Emojis oder ein kurzes Statement ohne Bedarf für den Bot ist.\n\n"
            "Letzte Nachrichten:\n"
            + ("\n".join(recent) if recent else "(keine)")
            + f"\n\nNeue Nachricht von {message.author.display_name}: {message.content}\n\n"
              "Antworte ausschließlich mit einem Wort: JA oder NEIN."
    )

    try:
        resp = await client.chat.completions.create(
            model=model,
            messages=[{"role": "user", "content": prompt}],
            temperature=0.0,
            max_tokens=5,
        )
        verdict = (resp.choices[0].message.content or "").strip().upper()
        should_reply = verdict.startswith("JA")
        print(f"[GATEKEEPER] verdict={verdict!r} -> {should_reply} für {message.content!r}")
        return should_reply
    except Exception as exc:
        print(f"[GATEKEEPER ERROR] {type(exc).__name__}: {exc}")
        return False


@bot.event
async def on_ready():
    activity = discord.Game(name=BOT_STATUS)
    await bot.change_presence(activity=activity)
    print(f"{BOT_NAME} ist online als {bot.user} (ID: {bot.user.id if bot.user else 'None'}).")


@bot.event
async def on_message(message: discord.Message):
    if message.author.bot:
        return

    print(
        f"[ON_MESSAGE] channel={message.channel.id} author={message.author} "
        f"mentions={[u.id for u in message.mentions]} "
        f"role_mentions={[r.id for r in message.role_mentions]} "
        f"content={message.content!r}"
    )

    ctx = await bot.get_context(message)
    if ctx.valid:
        await bot.process_commands(message)
        return

    now = time.monotonic()
    session_key = (message.channel.id, message.author.id)

    role_mentioned = (
            message.guild is not None
            and message.guild.me is not None
            and any(
        role in message.role_mentions
        for role in message.guild.me.roles
        if not role.is_default()
    )
    )
    mentioned = RESPOND_TO_MENTIONS and (
            (bot.user is not None and bot.user in message.mentions) or role_mentioned
    )
    replied_to_orbit = (
            message.reference is not None
            and message.reference.resolved is not None
            and bot.user is not None
            and message.reference.resolved.author.id == bot.user.id
    )
    triggered = False

    if RESPOND_TO_TRIGGERS and trigger_check is not None:
        try:
            triggered = bool(trigger_check(message.content))
        except TypeError:
            triggered = bool(trigger_check(message))

    in_followup = active_sessions.get(session_key, 0.0) > now

    if (in_followup or mentioned or replied_to_orbit) and _is_stop_message(message.content):
        active_sessions.pop(session_key, None)
        print(f"[SESSION] Beendet für {session_key} durch Stop-Trigger.")
        try:
            await message.add_reaction("👋")
        except Exception:
            pass
        return

    should_respond = mentioned or triggered or replied_to_orbit or in_followup

    if (now - last_bot_reply_at.get(message.channel.id, 0.0)) < CHANNEL_COOLDOWN:
        if not mentioned:
            return

    if not should_respond and AUTO_DETECT_AI:
        should_respond = await _should_join_conversation(message)

    if not should_respond:
        return

    active_sessions[session_key] = now + FOLLOWUP_SECONDS

    if reaction_handler is not None:
        try:
            result = reaction_handler(message)
            if hasattr(result, "__await__"):
                await result
        except Exception as exc:
            print(f"[REACTIONS ERROR] {exc}")

    clean_content = message.content
    if bot.user:
        clean_content = clean_content.replace(f"<@{bot.user.id}>", "").replace(
            f"<@!{bot.user.id}>", ""
        )
    if message.guild and message.guild.me:
        for role in message.guild.me.roles:
            if not role.is_default():
                clean_content = clean_content.replace(f"<@&{role.id}>", "")
    clean_content = clean_content.strip()

    async with message.channel.typing():
        reply = await orbit_ai.generate_response(
            channel_id=message.channel.id,
            username=message.author.display_name,
            message=clean_content or message.content,
        )
        typing_delay = min(1.0 + len(reply) * 0.025, 4.5)
        await asyncio.sleep(typing_delay)

    last_bot_reply_at[message.channel.id] = time.monotonic()
    for chunk in _split_discord_message(reply):
        await message.channel.send(chunk)


@bot.command(name="orbit")
async def orbit_command(ctx: commands.Context, *, prompt: str):
    async with ctx.typing():
        reply = await orbit_ai.generate_response(
            channel_id=ctx.channel.id,
            username=ctx.author.display_name,
            message=prompt,
        )
        typing_delay = min(1.0 + len(reply) * 0.025, 4.5)
        await asyncio.sleep(typing_delay)
    last_bot_reply_at[ctx.channel.id] = time.monotonic()
    for chunk in _split_discord_message(reply):
        await ctx.send(chunk)


def main():
    token = os.getenv("DISCORD_TOKEN")
    if not token:
        raise RuntimeError("DISCORD_TOKEN fehlt in der .env!")
    bot.run(token)


if __name__ == "__main__":
    main()