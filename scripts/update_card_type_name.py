import json
import sqlite3
import time
import urllib.error
import urllib.request
from pathlib import Path


DB_PATH = Path(r"E:\工具\MyCardBase\card_collection.db")
API_URL = "https://ygocdb.com/api/v0/card/{card_number}"
REQUEST_HEADERS = {
    "User-Agent": "MyCardBase/1.0 (card_typeName updater)",
    "Accept": "application/json",
}
REQUEST_TIMEOUT_SECONDS = 20
RETRY_COUNT = 3
RETRY_SLEEP_SECONDS = 1.5


def fetch_card_type_name(card_number: int) -> str | None:
    url = API_URL.format(card_number=card_number)
    request = urllib.request.Request(url, headers=REQUEST_HEADERS)

    last_error: Exception | None = None
    for attempt in range(1, RETRY_COUNT + 1):
        try:
            with urllib.request.urlopen(request, timeout=REQUEST_TIMEOUT_SECONDS) as response:
                payload = json.load(response)
            text = payload.get("text") or {}
            card_type_name = text.get("types")
            if isinstance(card_type_name, str):
                return card_type_name.strip()
            return None
        except Exception as exc:
            last_error = exc
            if attempt < RETRY_COUNT:
                time.sleep(RETRY_SLEEP_SECONDS)

    if last_error is not None:
        raise last_error
    return None


def main() -> None:
    conn = sqlite3.connect(DB_PATH)
    conn.row_factory = sqlite3.Row
    cur = conn.cursor()

    rows = cur.execute(
        """
        SELECT card_id, card_number
        FROM cards
        WHERE card_number IS NOT NULL
        ORDER BY card_id
        """
    ).fetchall()

    updated = 0
    skipped = 0
    failed: list[tuple[int, int, str]] = []

    for row in rows:
        card_id = int(row["card_id"])
        card_number = int(row["card_number"])
        try:
            card_type_name = fetch_card_type_name(card_number)
            if not card_type_name:
                skipped += 1
                continue

            cur.execute(
                """
                UPDATE cards
                SET card_typeName = ?
                WHERE card_id = ?
                """,
                (card_type_name, card_id),
            )
            updated += 1
        except urllib.error.HTTPError as exc:
            failed.append((card_id, card_number, f"HTTP {exc.code}"))
        except Exception as exc:
            failed.append((card_id, card_number, str(exc)))

    conn.commit()

    missing_after = cur.execute(
        """
        SELECT COUNT(*) FROM cards
        WHERE card_typeName IS NULL OR TRIM(card_typeName) = ''
        """
    ).fetchone()[0]

    print(
        json.dumps(
            {
                "total": len(rows),
                "updated": updated,
                "skipped": skipped,
                "failed": len(failed),
                "missing_after": missing_after,
                "failures": failed[:20],
            },
            ensure_ascii=False,
            indent=2,
        )
    )

    conn.close()


if __name__ == "__main__":
    main()
