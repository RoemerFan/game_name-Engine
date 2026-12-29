import os
import re
from groq import AsyncGroq
from ai.local_responses import generate_local_response
from config import GROQ_MODEL, MAX_HISTORY

try:
    from personality.personality_config import build_system_prompt

    SYSTEM_PERSONALITY = build_system_prompt()
except ImportError:
    SYSTEM_PERSONALITY = "Du bist Orbit, ein lockeres Mitglied auf einem Discord-Server."


def _strip_think_blocks(text: str) -> str:
    return re.sub(r"<think>.*?</think>\s*", "", text, flags=re.DOTALL).strip()


class OrbitAI:
    def __init__(self):
        api_key = os.getenv("GROQ_API_KEY")
        if not api_key:
            raise RuntimeError("GROQ_API_KEY fehlt!")

        self.client = AsyncGroq(api_key=api_key)
        self.model = os.getenv("GROQ_MODEL", GROQ_MODEL)
        self.histories = {}
        self.max_history = int(os.getenv("MAX_HISTORY", str(MAX_HISTORY)))

    async def generate_response(self, channel_id, username, message):
        if channel_id not in self.histories:
            self.histories[channel_id] = []

        history = self.histories[channel_id]
        history.append({"role": "user", "content": f"{username}: {message}"})
        history[:] = history[-self.max_history:]

        messages = [
            {"role": "system", "content": SYSTEM_PERSONALITY},
            *history,
        ]

        try:
            response = await self.client.chat.completions.create(
                model=self.model,
                messages=messages,
                temperature=0.85,
                max_tokens=200,
                presence_penalty=0.3,
                frequency_penalty=0.2,
            )
            raw_answer = response.choices[0].message.content or ""
            answer = _strip_think_blocks(raw_answer)
        except Exception as exc:
            print(f"[GROQ ERROR] {type(exc).__name__}: {exc}")
            fallback_history = [{"username": username, "message": message}]
            return await generate_local_response(username, message, fallback_history)

        if not answer:
            return "Moment, ich muss kurz nachdenken ..."

        history.append({"role": "assistant", "content": answer})
        history[:] = history[-self.max_history:]
        return answer