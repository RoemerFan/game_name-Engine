import json
import os
import subprocess
import urllib.request

DISCORD_WEBHOOK_URL = os.environ["DISCORD_WEBHOOK_URL"].strip().strip('"').strip("'")
ITCH_TARGET = os.environ["roemerfan/factokreativ"].strip()          # z. B. "dein-user/factocreative:demo-win64"
BUILD_DIR = os.environ["BUILD_DIR"].strip()              # z. B. "C:/Builds/Factocreative_Demo"
ITCH_URL = os.environ.get("ITCH_URL", "https://roemerfan.itch.io/factokreativ").strip()


def run_butler_push(version: str) -> None:
    cmd = [
        "butler",
        "push",
        BUILD_DIR,
        ITCH_TARGET,
        "--userversion",
        version,
    ]
    print("Starte:", " ".join(cmd))
    subprocess.run(cmd, check=True)


def post_discord_release(version: str, notes: str) -> None:
    embed = {
        "title": f"Factocreative {version} ist live auf itch.io!",
        "url": ITCH_URL,
        "color": 0xFA5C5C,
        "fields": [
            {"name": "Channel", "value": f"{ITCH_TARGET.split(':')[-1]}" if ":" in ITCH_TARGET else "demo", "inline": True},
            {"name": "Version", "value": f"{version}", "inline": True},
        ],
        "description": notes[:2000] if notes else "Neuer Test-Build wurde hochgeladen.",
        "footer": {"text": "Factocreative Release-Pipeline via butler"},
    }
    payload = json.dumps({"content": "", "embeds": [embed]}).encode("utf-8")
    req = urllib.request.Request(
        DISCORD_WEBHOOK_URL,
        data=payload,
        headers={"Content-Type": "application/json", "User-Agent": "factocreative-butler/1.0"},
        method="POST",
    )
    with urllib.request.urlopen(req, timeout=15):
        pass


def main() -> None:
    version = os.environ.get("RELEASE_VERSION", "v0.1.0-demo").strip()
    notes = os.environ.get("RELEASE_NOTES", "Erster Test-Build hochgeladen. Feedback willkommen!").strip()

    run_butler_push(version)
    post_discord_release(version, notes)
    print("Upload und Discord-Ping erfolgreich abgeschlossen.")


if name == "main":
    main()
