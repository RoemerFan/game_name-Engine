import json
import os
import urllib.request

WEBHOOK_URL = os.environ["DISCORD_WEBHOOK_URL"]
STATE_FILE = "last_shop_alert.txt"

GROUPS = {
    "DDLC": (
        "monika", "sayori", "yuri", "natsuki",
        "doki doki", "ddlc", "literature club",
    ),
    "Murder Drones": (
        "murder drones", "uzi", "serial designation",
        "cyn", "cynessa",
    ),
    "Back to the Future": (
        "back to the future", "zurück in die zukunft",
        "delorean", "marty mcfly", "doc brown",
    ),
}


def fetch_shop(lang: str = "en") -> dict:
    url = f"https://fortnite-api.com/v2/shop?lang={lang}"
    req = urllib.request.Request(url, headers={"User-Agent": "fn-shop-watcher/1.1"})
    with urllib.request.urlopen(req, timeout=20) as resp:
        return json.loads(resp.read().decode("utf-8"))


def collect_entry_texts(shop_data: dict) -> list[str]:
    entries = shop_data.get("data", {}).get("entries", [])
    texts = []
    for entry in entries:
        parts = []
        if bundle := entry.get("bundle"):
            parts.append(bundle.get("name", ""))
        for item in entry.get("brItems", []):
            parts.append(item.get("name", ""))
        if dev_name := entry.get("devName"):
            parts.append(dev_name)
        joined = " | ".join(p for p in parts if p)
        if joined:
            texts.append(joined)
    return texts


def find_hits(all_texts: list[str]) -> dict[str, list[str]]:
    grouped: dict[str, set[str]] = {name: set() for name in GROUPS}
    for text in all_texts:
        low = text.lower()
        for group_name, keywords in GROUPS.items():
            if any(k in low for k in keywords):
                grouped[group_name].add(text)
    return {k: sorted(v) for k, v in grouped.items() if v}


def post_discord(content: str) -> None:
    payload = json.dumps({"content": content}).encode("utf-8")
    req = urllib.request.Request(
        WEBHOOK_URL,
        data=payload,
        headers={"Content-Type": "application/json", "User-Agent": "fn-shop-watcher/1.1"},
        method="POST",
    )
    with urllib.request.urlopen(req, timeout=15):
        pass


def main() -> None:
    shop_en = fetch_shop("en")
    shop_de = fetch_shop("de")

    shop_id = str(shop_en.get("data", {}).get("hash") or shop_en.get("data", {}).get("date", ""))
    combined_texts = collect_entry_texts(shop_en) + collect_entry_texts(shop_de)
    hits = find_hits(combined_texts)

    if not hits:
        print("No matches today.")
        return

    signature = f"{shop_id}:{json.dumps(hits, sort_keys=True)}"
    prev = open(STATE_FILE, encoding="utf-8").read().strip() if os.path.exists(STATE_FILE) else ""
    if signature == prev:
        print("Treffer bereits gemeldet.")
        return

    lines = ["@here Fortnite-Shop-Treffer entdeckt:"]
    for group_name, items in hits.items():
        lines.append(f"**{group_name}:** " + ", ".join(items))

    post_discord("\n".join(lines))
    with open(STATE_FILE, "w", encoding="utf-8") as f:
        f.write(signature)
    print("Discord-Ping gesendet.")


if __name__ == "__main__":
    main()
hat
Kontextmenü