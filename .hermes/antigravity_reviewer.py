"""
Antigravity Reviewer — WaveBench Pro Coordination Script
=========================================================
Ich (Antigravity) rufe dieses Script auf um:
1. Den aktuellen Status zu prüfen
2. Result-Dateien von Hermes zu lesen
3. Reviews zu schreiben
4. Nächste Tasks zu formulieren

Dieses Script SCHREIBT KEINEN QUELLCODE. Es ist nur für Koordination.

Usage:
    python antigravity_reviewer.py status          -- zeigt aktuellen Stand
    python antigravity_reviewer.py check_result    -- prüft ob ein Result vorhanden
    python antigravity_reviewer.py list_tasks      -- alle Tasks + Status
"""
from __future__ import annotations

import json
import sys
from datetime import datetime, timezone
from pathlib import Path

HERMES_DIR = Path(r"D:\develop\WellenEditor\.hermes")
REPO = Path(r"D:\develop\WellenEditor")


def now_iso():
    return datetime.now(timezone.utc).isoformat()


def read_status() -> dict:
    return json.loads((HERMES_DIR / "status.json").read_text(encoding="utf-8"))


def cmd_status():
    s = read_status()
    print(f"\n{'='*60}")
    print(f"WaveBenchPro Coordination Status")
    print(f"{'='*60}")
    print(f"  Current Task : {s.get('current_task')}")
    print(f"  State        : {s.get('state')}")
    print(f"  Loop Count   : {s.get('loop_count', 0)}")
    print(f"  Last Updated : {s.get('last_updated')}")
    print(f"  Notes        : {s.get('notes')}")
    print()


def cmd_check_result():
    s = read_status()
    task_id = s.get("current_task", "")
    num = task_id.replace("task_", "")
    result_path = HERMES_DIR / "results" / f"result_{num}.md"
    if result_path.exists():
        print(f"[OK] Result gefunden: {result_path}")
        print(result_path.read_text(encoding="utf-8"))
    else:
        print(f"[WAIT] Kein Result für {task_id} vorhanden. Hermes arbeitet noch.")


def cmd_list_tasks():
    tasks = sorted((HERMES_DIR / "tasks").glob("task_*.md"))
    results = {p.stem.replace("result_", "task_"): p for p in (HERMES_DIR / "results").glob("result_*.md")}
    reviews = {p.stem.replace("review_", "task_"): p for p in (HERMES_DIR / "reviews").glob("review_*.md")}

    print(f"\n{'Task':<12} {'Result':<10} {'Review':<10}")
    print("-" * 36)
    for t in tasks:
        tid = t.stem
        has_result = "✓" if tid in results else "·"
        has_review = "✓" if tid in reviews else "·"
        print(f"  {tid:<10} {has_result:<10} {has_review:<10}")
    print()


if __name__ == "__main__":
    cmd = sys.argv[1] if len(sys.argv) > 1 else "status"
    if cmd == "status":
        cmd_status()
    elif cmd == "check_result":
        cmd_check_result()
    elif cmd == "list_tasks":
        cmd_list_tasks()
    else:
        print(f"Unknown command: {cmd}")
        sys.exit(1)
