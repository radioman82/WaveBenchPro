import argparse
import hashlib
import json
import os
import re
import sqlite3
import time
from collections import defaultdict

VST3_ROOT = r"C:\Program Files\Common Files\VST3"
ARTURIA_DB = r"C:\ProgramData\Arturia\Presets\db.db3"
ARTURIA_PRESETS_ROOT = r"C:\ProgramData\Arturia\Presets"
SKIP_TYPES = {"drums", "sound effects", "sequence", "template", "vocal", "percussion"}
SINGLE_NOTE_TYPES = {"bass", "synth lead", "lead"}
MONO_SYNTHS = {
    "acid v", "mini v3", "mini v4", "arp 2600 v3",
    "korg ms-20 v", "minibrute v", "buchla easel v", "synthi v",
}

def emit(payload: dict):
    print("SF_EVENT:" + json.dumps(payload, ensure_ascii=False), flush=True)

def parse_char_field(raw: str) -> dict:
    parsed = {}
    for part in (raw or "").split(";"):
        part = part.strip()
        if "," in part:
            k, v = part.split(",", 1)
            parsed[k.strip()] = v.strip().replace("|", ", ")
    return parsed

def scan_vst3_files(root_dir: str) -> dict:
    found = {}
    if not os.path.isdir(root_dir):
        return found
    for r, dirs, files in os.walk(root_dir):
        # Handle .vst3 bundles (directories on Windows) as leaf entries.
        for d in list(dirs):
            if d.lower().endswith(".vst3"):
                full = os.path.join(r, d)
                stem = d[:-5]
                try:
                    mt = os.path.getmtime(full)
                except OSError:
                    mt = 0.0
                found[stem.lower()] = (stem, full, mt)
                dirs.remove(d)
        for f in files:
            if f.lower().endswith(".vst3"):
                full = os.path.join(r, f)
                stem = f[:-5]
                try:
                    mt = os.path.getmtime(full)
                except OSError:
                    mt = 0.0
                found[stem.lower()] = (stem, full, mt)
    return found

def recommend_mode(instrument: str, ptype: str, comment: str) -> str:
    t_low = (ptype or "").strip().lower()
    if t_low in SKIP_TYPES:
        return "skip"
    if instrument.strip().lower() in MONO_SYNTHS:
        return "single_notes"
    if t_low in SINGLE_NOTE_TYPES:
        return "single_notes"
    if "chord mode" in (comment or "").lower():
        return "single_notes"
    return "unique_chords"

def init_db(con: sqlite3.Connection):
    con.execute("""
        CREATE TABLE IF NOT EXISTS meta (
            key TEXT PRIMARY KEY,
            value TEXT
        )
    """)
    con.execute("""
        CREATE TABLE IF NOT EXISTS presets (
            id TEXT PRIMARY KEY,
            instrument TEXT,
            preset_name TEXT,
            type TEXT,
            subtype TEXT,
            styles TEXT,
            genres TEXT,
            characteristics TEXT,
            bank TEXT,
            comment TEXT,
            recommended_mode TEXT,
            ready_to_render INTEGER,
            vst3_path TEXT,
            local_preset_path TEXT,
            vst3_mtime REAL,
            source TEXT
        )
    """)
    con.commit()

def compute_fingerprint(vst3_map: dict, db_mtime: float, std_roots: list[str]) -> str:
    h = hashlib.sha256()
    h.update(f"arturia_db:{db_mtime:.3f}\n".encode("utf-8"))
    for k in sorted(vst3_map.keys()):
        _, path, mt = vst3_map[k]
        h.update(f"{path}|{mt:.3f}\n".encode("utf-8"))
    for sr in std_roots:
        if os.path.isdir(sr):
            try:
                h.update(f"std:{sr}|{os.path.getmtime(sr):.3f}\n".encode("utf-8"))
            except OSError:
                pass
    return h.hexdigest()

def build_local_arturia_index() -> dict:
    index = {}
    if not os.path.isdir(ARTURIA_PRESETS_ROOT):
        return index
    for inst in os.listdir(ARTURIA_PRESETS_ROOT):
        inst_dir = os.path.join(ARTURIA_PRESETS_ROOT, inst)
        if not os.path.isdir(inst_dir):
            continue
        il = inst.lower()
        for root, _, files in os.walk(inst_dir):
            for f in files:
                if os.path.splitext(f)[1].lower() in (".png", ".jpg", ".db3", ".txt", ".json", ".xml"):
                    continue
                index[(il, f.lower())] = os.path.join(root, f)
    return index

def load_arturia_rows(vst3_map: dict) -> list[dict]:
    if not os.path.isfile(ARTURIA_DB):
        return []
    local_index = build_local_arturia_index()
    con = sqlite3.connect(f"file:{ARTURIA_DB}?mode=ro", uri=True)
    con.row_factory = sqlite3.Row
    cur = con.cursor()
    tables = [r[0] for r in cur.execute("SELECT name FROM sqlite_master WHERE type='table'").fetchall()]
    schema = {t: [c[1] for c in cur.execute(f'PRAGMA table_info("{t}")').fetchall()] for t in tables}
    attr_table = next((t for t, cols in schema.items() if {"preset_key", "name", "value"}.issubset(set(cols))), None)

    def score_table(t, cols):
        if t == attr_table:
            return -1
        cl = {c.lower() for c in cols}
        sc = sum(2 for kw in ("file", "path", "instrument", "pack", "bank", "designer", "comment", "author", "type") if any(kw in c for c in cl))
        if any(c in cl for c in ("key_id", "id", "preset_key", "preset_id")):
            sc += 3
        return sc

    main_table = max(tables, key=lambda t: score_table(t, schema[t]))
    main_cols = schema[main_table]
    id_col = next((c for c in main_cols if c.lower() in ("key_id", "preset_key", "id", "preset_id")), main_cols[0])
    main_rows = cur.execute(f'SELECT * FROM "{main_table}"').fetchall()
    attrs_by_key = defaultdict(dict)
    if attr_table:
        for ar in cur.execute(f'SELECT preset_key, name, value FROM "{attr_table}"'):
            attrs_by_key[ar["preset_key"]][ar["name"]] = ar["value"]
    con.close()

    def pick(row, *candidates):
        for cand in candidates:
            for c in main_cols:
                if c.lower() == cand.lower():
                    return row[c] or ""
        for cand in candidates:
            for c in main_cols:
                if cand.lower() in c.lower():
                    return row[c] or ""
        return ""

    results = []
    for r in main_rows:
        a = attrs_by_key.get(r[id_col], {})
        cp = parse_char_field(a.get("Characteristics", ""))
        db_path = str(pick(r, "file", "path"))
        inst_from_path, rel_path, bank_folder = "", "", ""
        m = re.search(r"[/\\]Presets[/\\]([^/\\]+)[/\\](.+)$", db_path, re.IGNORECASE)
        if m:
            inst_from_path = m.group(1).strip()
            rel_path = m.group(2).strip()
            parts = [p for p in re.split(r"[/\\]", rel_path) if p]
            bank_folder = parts[-2] if len(parts) >= 2 else ""
        instrument = inst_from_path or str(pick(r, "instrument", "plugin", "synth", "product"))
        if not instrument:
            continue
        vinfo = vst3_map.get(instrument.lower())
        if not vinfo:
            continue
        disp_inst, vst3_path, vst3_mtime = vinfo
        preset_name = str(pick(r, "name", "preset_name") or a.get("OriginalPresetName", "")).strip()
        if not preset_name:
            continue
        ptype = str(a.get("Type") or pick(r, "type", "category")).strip()
        subtype = str(a.get("Subtype") or pick(r, "subtype")).strip()
        bank = bank_folder or str(a.get("OriginalPackName") or pick(r, "bank", "pack"))
        comment = str(pick(r, "comment", "description")).replace("\r", " ").replace("\n", " ").strip()

        local_path = ""
        if inst_from_path and rel_path:
            cand = os.path.join(ARTURIA_PRESETS_ROOT, inst_from_path, *re.split(r"[/\\]", rel_path))
            if os.path.isfile(cand):
                local_path = cand
        if not local_path and db_path and os.path.isfile(db_path):
            local_path = db_path
        if not local_path:
            hit = local_index.get((inst_from_path.lower() or instrument.lower(), preset_name.lower()))
            if hit and os.path.isfile(hit):
                local_path = hit

        ready = bool(os.path.exists(vst3_path) and local_path and os.path.isfile(local_path))
        rec_mode = recommend_mode(disp_inst, ptype, comment)
        pid = "art_" + hashlib.sha256(f"{disp_inst}|{preset_name}|{local_path}".encode("utf-8")).hexdigest()[:16]
        results.append({
            "id": pid,
            "instrument": disp_inst,
            "preset_name": preset_name,
            "type": ptype,
            "subtype": subtype,
            "styles": cp.get("Styles", ""),
            "genres": cp.get("Genres", ""),
            "characteristics": cp.get("Characteristics", ""),
            "bank": bank,
            "comment": comment,
            "recommended_mode": rec_mode,
            "ready_to_render": ready,
            "vst3_path": vst3_path,
            "local_preset_path": local_path,
            "vst3_mtime": vst3_mtime,
            "source": "arturia",
        })
    return results

def load_standard_vstpresets(vst3_map: dict, roots: list[str]) -> list[dict]:
    results = []
    seen = set()
    for root in roots:
        if not os.path.isdir(root):
            continue
        for r, _, files in os.walk(root):
            for f in files:
                if not f.lower().endswith(".vstpreset"):
                    continue
                full = os.path.join(r, f)
                if full.lower() in seen:
                    continue
                seen.add(full.lower())
                folder_parts = [p for p in re.split(r"[/\\]", os.path.relpath(r, root)) if p and p != "."]
                inst_match = None
                for part in reversed(folder_parts):
                    hit = vst3_map.get(part.lower()) or vst3_map.get(part.replace("_", " ").lower())
                    if hit:
                        inst_match = hit
                        break
                if not inst_match:
                    continue
                disp_inst, vst3_path, vst3_mtime = inst_match
                pname = os.path.splitext(f)[0]
                bank = folder_parts[-1] if folder_parts else ""
                pid = "vstp_" + hashlib.sha256(full.lower().encode("utf-8")).hexdigest()[:16]
                results.append({
                    "id": pid,
                    "instrument": disp_inst,
                    "preset_name": pname,
                    "type": "",
                    "subtype": "",
                    "styles": "",
                    "genres": "",
                    "characteristics": "",
                    "bank": bank,
                    "comment": "",
                    "recommended_mode": recommend_mode(disp_inst, "", ""),
                    "ready_to_render": os.path.exists(vst3_path) and os.path.isfile(full),
                    "vst3_path": vst3_path,
                    "local_preset_path": full,
                    "vst3_mtime": vst3_mtime,
                    "source": "vstpreset",
                })
    return results

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--db", required=True)
    ap.add_argument("--snapshot", required=True)
    ap.add_argument("--force", action="store_true")
    args = ap.parse_args()

    t0 = time.time()
    os.makedirs(os.path.dirname(os.path.abspath(args.db)), exist_ok=True)
    con = sqlite3.connect(args.db)
    init_db(con)

    docs = os.path.join(os.path.expanduser("~"), "Documents", "VST3 Presets")
    std_roots = [docs, r"C:\ProgramData\VST3 Presets"]
    vst3_map = scan_vst3_files(VST3_ROOT)
    db_mtime = os.path.getmtime(ARTURIA_DB) if os.path.isfile(ARTURIA_DB) else 0.0
    fp = compute_fingerprint(vst3_map, db_mtime, std_roots)

    row = con.execute("SELECT value FROM meta WHERE key='fingerprint'").fetchone()
    existing_count = con.execute("SELECT COUNT(*) FROM presets").fetchone()[0]
    if not args.force and row and row[0] == fp and existing_count > 0 and os.path.isfile(args.snapshot):
        ready = con.execute("SELECT COUNT(*) FROM presets WHERE ready_to_render=1").fetchone()[0]
        con.close()
        emit({
            "event": "delta_scan_done",
            "changed": False,
            "total": existing_count,
            "ready": ready,
            "elapsed_sec": round(time.time() - t0, 3),
            "message": f"Keine Änderungen ({existing_count} Presets aktiv).",
        })
        return

    rows = load_arturia_rows(vst3_map)
    rows.extend(load_standard_vstpresets(vst3_map, std_roots))

    con.execute("DELETE FROM presets")
    con.executemany("""
        INSERT OR REPLACE INTO presets
        (id, instrument, preset_name, type, subtype, styles, genres, characteristics, bank, comment,
         recommended_mode, ready_to_render, vst3_path, local_preset_path, vst3_mtime, source)
        VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)
    """, [
        (
            x["id"], x["instrument"], x["preset_name"], x["type"], x["subtype"], x["styles"],
            x["genres"], x["characteristics"], x["bank"], x["comment"], x["recommended_mode"],
            1 if x["ready_to_render"] else 0, x["vst3_path"], x["local_preset_path"],
            x["vst3_mtime"], x["source"],
        )
        for x in rows
    ])
    con.execute("INSERT OR REPLACE INTO meta (key, value) VALUES ('fingerprint', ?)", (fp,))
    con.commit()
    ready = sum(1 for x in rows if x["ready_to_render"])
    con.close()

    tmp = args.snapshot + ".tmp"
    with open(tmp, "w", encoding="utf-8") as f:
        json.dump(rows, f, ensure_ascii=False)
    os.replace(tmp, args.snapshot)

    emit({
        "event": "delta_scan_done",
        "changed": True,
        "total": len(rows),
        "ready": ready,
        "elapsed_sec": round(time.time() - t0, 3),
        "message": f"Katalog aktualisiert: {len(rows)} Presets ({ready} renderbar).",
    })

if __name__ == "__main__":
    main()
