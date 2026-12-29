import json
import os
import re
import struct
import sys
import numpy as np
from mido import Message
from pedalboard import load_plugin
from pedalboard.io import AudioFile

START_PAD = 0.05
FADE_OUT_MS = 25.0
VELOCITY = 110
NOTE_NAMES = ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"]
NOTE_FILES = ["C", "Cs", "D", "Ds", "E", "F", "Fs", "G", "Gs", "A", "As", "B"]
CHORD_INTERVALS = {
    "maj": [0, 4, 7], "min": [0, 3, 7], "dim": [0, 3, 6],
    "maj7": [0, 4, 7, 11], "min7": [0, 3, 7, 10], "dom7": [0, 4, 7, 10],
}
JUCE_B64 = ".ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+"

def emit(payload: dict):
    print("SF_EVENT:" + json.dumps(payload, ensure_ascii=False), flush=True)

def juce_b64_encode(data: bytes) -> str:
    out = [f"{len(data)}."]
    bit_buf = 0
    num_bits = 0
    for b in data:
        bit_buf |= b << num_bits
        num_bits += 8
        while num_bits >= 6:
            out.append(JUCE_B64[bit_buf & 63])
            bit_buf >>= 6
            num_bits -= 6
    if num_bits > 0:
        out.append(JUCE_B64[bit_buf & 63])
    return "".join(out)

def build_raw_state(preset_bytes: bytes, template_state: bytes) -> bytes:
    xml = template_state[8:].rstrip(b"\x00").decode("utf-8")
    encoded = juce_b64_encode(preset_bytes)
    xml = re.sub(r"<IComponent>.*?</IComponent>", lambda _: f"<IComponent>{encoded}</IComponent>", xml, flags=re.DOTALL)
    xml = re.sub(r"<IEditController>.*?</IEditController>", lambda _: f"<IEditController>{encoded}</IEditController>", xml, flags=re.DOTALL)
    xml_bytes = xml.encode("utf-8")
    return b"VC2!" + struct.pack("<I", len(xml_bytes)) + xml_bytes + b"\x00"

def safe_name(s: str) -> str:
    return re.sub(r'[<>:"/\\|?*]+', "_", s).strip(" .") or "untitled"

def postprocess(audio: np.ndarray, sr: int, normalize_db: float | None):
    trim = int(max(0.0, START_PAD - 0.002) * sr)
    if trim < audio.shape[1]:
        audio = audio[:, trim:]
    peak = float(np.max(np.abs(audio)))
    if peak < 1e-3:
        return None, peak
    if normalize_db is not None:
        audio = audio * ((10.0 ** (normalize_db / 20.0)) / peak)
    fade = int(sr * FADE_OUT_MS / 1000.0)
    if 0 < fade < audio.shape[1]:
        audio[:, -fade:] *= np.linspace(1.0, 0.0, fade, dtype=audio.dtype)
    return audio, peak

def main():
    job_path = sys.argv[1]
    with open(job_path, "r", encoding="utf-8") as f:
        job = json.load(f)
    sr = int(job.get("sample_rate", 44100))
    bs = int(job.get("buffer_size", 512))
    norm_db = job.get("normalize_db", -1.0)
    skip_existing = bool(job.get("skip_existing", True))
    pool_dir = job["sample_pool_dir"]

    emit({"event": "loading_plugin", "instrument": job["instrument"], "vst3_path": job["vst3_path"]})
    plugin = load_plugin(job["vst3_path"])
    template_state = plugin.raw_state

    for task in job.get("tasks", []):
        mode = task.get("mode", "unique_chords")
        preset_name = task["preset_name"]
        preset_path = task["preset_path"]
        base_midi = int(task.get("base_midi", 48))
        octaves = int(task.get("octaves", 1))
        hold_sec = float(task.get("hold_sec", 2.0))
        total_sec = float(task.get("total_sec", 3.5))
        chord_types = task.get("chord_types") or ["maj", "min", "dim"]

        with open(preset_path, "rb") as pf:
            plugin.raw_state = build_raw_state(pf.read(), template_state)

        if mode == "preview":
            notes = task.get("notes") or [base_midi, base_midi + 4, base_midi + 7]
            msgs = [Message("note_on", note=n, velocity=VELOCITY, time=START_PAD) for n in notes] + \
                   [Message("note_off", note=n, velocity=0, time=START_PAD + min(hold_sec, 1.2)) for n in notes]
            audio_raw = plugin(msgs, duration=START_PAD + min(total_sec, 2.0), sample_rate=sr, buffer_size=bs, reset=True)
            audio, peak = postprocess(audio_raw, sr, norm_db)
            out_wav = task["output_wav"]
            if audio is not None:
                os.makedirs(os.path.dirname(out_wav), exist_ok=True)
                with AudioFile(out_wav, "w", sr, audio.shape[0]) as af:
                    af.write(audio)
            emit({"event": "task_done", "role": task.get("role", ""), "preset_name": preset_name, "peak": peak, "output_wav": out_wav})
            continue

        note_label = f"{NOTE_FILES[base_midi % 12]}{(base_midi // 12) - 1}"
        prof_dir = f"single_notes_{note_label}_o{octaves}" if mode == "single_notes" else f"unique_chords_{note_label}"
        out_dir = os.path.join(pool_dir, safe_name(job["instrument"]), safe_name(preset_name), prof_dir)
        os.makedirs(out_dir, exist_ok=True)

        items = []
        if mode == "single_notes":
            for i in range(octaves * 12):
                m = base_midi + i
                if m > 108:
                    break
                o = (m // 12) - 1
                s = m % 12
                items.append((f"{NOTE_NAMES[s]}{o}", f"{NOTE_FILES[s]}{o}.wav", [m]))
        else:
            for s in range(12):
                for ct in chord_types:
                    ivs = CHORD_INTERVALS.get(ct)
                    if ivs:
                        items.append((f"{NOTE_NAMES[s]}_{ct}", f"{NOTE_FILES[s]}_{ct}.wav", [base_midi + s + iv for iv in ivs]))

        entries = {}
        for i, (key, fname, notes) in enumerate(items, start=1):
            out_wav = os.path.join(out_dir, fname)
            if skip_existing and os.path.isfile(out_wav):
                entries[key] = fname
                emit({"event": "progress", "role": task.get("role", ""), "preset_name": preset_name, "current": i, "total": len(items), "key": key})
                continue
            msgs = [Message("note_on", note=n, velocity=VELOCITY, time=START_PAD) for n in notes] + \
                   [Message("note_off", note=n, velocity=0, time=START_PAD + hold_sec) for n in notes]
            audio_raw = plugin(msgs, duration=START_PAD + total_sec, sample_rate=sr, buffer_size=bs, reset=True)
            audio, peak = postprocess(audio_raw, sr, norm_db)
            if audio is not None:
                with AudioFile(out_wav, "w", sr, audio.shape[0]) as af:
                    af.write(audio)
                entries[key] = fname
            emit({"event": "progress", "role": task.get("role", ""), "preset_name": preset_name, "current": i, "total": len(items), "key": key, "peak": peak})

        idx_path = os.path.join(out_dir, "preset_index.json")
        with open(idx_path, "w", encoding="utf-8") as idxf:
            json.dump({"instrument": job["instrument"], "preset_name": preset_name, "mode": mode, "base_midi": base_midi, "octaves": octaves, "sample_rate": sr, "entries": entries}, idxf, indent=2, ensure_ascii=False)
        emit({"event": "task_done", "role": task.get("role", ""), "preset_name": preset_name, "index_path": idx_path, "count": len(entries)})

    emit({"event": "job_done", "instrument": job["instrument"]})

if __name__ == "__main__":
    main()
