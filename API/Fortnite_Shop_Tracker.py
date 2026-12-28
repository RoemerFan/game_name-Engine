import json
import os
import re
import time
import urllib.error
import urllib.request
 
WEBHOOK_URL = os.environ["DISCORD_WEBHOOK_URL"].strip().strip('"').strip("'")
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
    "Zurück in die Zukunft": (
        "back to the future", "zurück in die zukunft",
        "delorean", "marty mcfly", "doc brown",
    ),
}
 
# Kompiliert Wortgrenzen-Patterns, damit z. B. "cyn" nicht in anderen Wörtern matcht
PATTERNS = {
    group: [re.compile(rf"\b{re.escape(kw)}\b", re.IGNORECASE) for kw in keywords]
    for group, keywords in GROUPS.items()
}
 
 
def fetch_shop(lang: str = "en", retries: int = 3) -> dict:
    url = f"https://fortnite-api.com/v2/shop?lang={lang}"
    req = urllib.request.Request(url, headers={"User-Agent": "fn-shop-watcher/1.2"})
    for attempt in range(1, retries + 1):
        try:
            with urllib.request.urlopen(req, timeout=20) as resp:
                return json.loads(resp.read().decode("utf-8"))
        except (urllib.error.URLError, TimeoutError) as err:
            if attempt == retries:
                raise
            print(f"API-Fehler ({lang}, Versuch {attempt}/{retries}): {err} – warte 5s...")
            time.sleep(5)
    return {}
 
 
def collect_entry_texts(shop_data: dict) -> list[tuple[str, str | None]]:
    entries = shop_data.get("data", {}).get("entries", [])
    results: list[tuple[str, str | None]] = []
 
    for entry in entries:
        parts = []
        image_url = None
 
        if bundle := entry.get("bundle"):
            if name := bundle.get("name"):
                parts.append(name)
            image_url = bundle.get("image") or image_url
 
        for key in ("brItems", "tracks", "cars", "vehicles", "legoKits"):
            for item in entry.get(key) or []:
                if name := (item.get("name") or item.get("title")):
                    parts.append(name)
                if not image_url and isinstance(item.get("images"), dict):
                    image_url = item["images"].get("smallIcon") or item["images"].get("icon")
 
        if dev_name := entry.get("devName"):
            parts.append(dev_name)
 
        # Deduplizieren pro Eintrag, Reihenfolge behalten
        unique_parts = list(dict.fromkeys(p.strip() for p in parts if p and p.strip()))
        if unique_parts:
            results.append((" | ".join(unique_parts), image_url))
 
    return results
 
 
def find_hits(all_entries: list[tuple[str, str | None]]) -> tuple[dict[str, list[str]], str | None]:
    grouped: dict[str, set[str]] = {name: set() for name in GROUPS}
    thumbnail = None
 
    for text, img in all_entries:
        for group_name, regex_list in PATTERNS.items():
            if any(rx.search(text) for rx in regex_list):
                grouped[group_name].add(text)
                if img and not thumbnail:
                    thumbnail = img
 
    cleaned = {k: sorted(v) for k, v in grouped.items() if v}
    return cleaned, thumbnail
 
 
def post_discord(hits: dict[str, list[str]], thumbnail: str | None) -> None:
    fields = []
    for group_name, items in hits.items():
        value = "\n".join(f"• {item}" for item in items)
        if len(value) > 1000:
            value = value[:997] + "…"
        fields.append({"name": group_name, "value": value, "inline": False})
 
    embed = {
        "title": "Fortnite Item-Shop Treffer!",
        "color": 0xFF66B2,
        "fields": fields,
        "footer": {"text": "Automatischer Check via fortnite-api.com"},
    }
    if thumbnail:
        embed["thumbnail"] = {"url": thumbnail}
 
    payload = json.dumps({"content": "@here", "embeds": [embed]}).encode("utf-8")
    req = urllib.request.Request(
        WEBHOOK_URL,
        data=payload,
        headers={"Content-Type": "application/json", "User-Agent": "fn-shop-watcher/1.2"},
        method="POST",
    )
    with urllib.request.urlopen(req, timeout=15):
        pass
 
 
def main() -> None:
    shop_en = fetch_shop("en")
    shop_de = fetch_shop("de")
 
    shop_id = str(shop_en.get("data", {}).get("hash") or shop_en.get("data", {}).get("date", ""))
    combined = collect_entry_texts(shop_en) + collect_entry_texts(shop_de)
    hits, thumbnail = find_hits(combined)
 
    if not hits:
        print("Keine Treffer heute.")
        return
 
    signature = f"{shop_id}:{json.dumps(hits, sort_keys=True)}"
    prev = open(STATE_FILE, encoding="utf-8").read().strip() if os.path.exists(STATE_FILE) else ""
    if signature == prev:
        print("Treffer bereits gemeldet.")
        return
 
    post_discord(hits, thumbnail)
    with open(STATE_FILE, "w", encoding="utf-8") as f:
        f.write(signature)
    print("Discord-Ping gesendet.")
 
 
if __name__ == "__main__":
    main()
 
