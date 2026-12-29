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
FADE_OUT_MS = 15.0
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

def main():
    job_path = sys.argv[1]
    with open(job_path, "r", encoding="utf-8") as f:
        job = json.load(f)
    sr = int(job.get("sample_rate", 44100))
    bs = int(job.get("buffer_size", 512))
    bpm = float(job.get("bpm", 120.0))
    total_beats = float(job.get("total_beats", 32.0))
    loop_exact = bool(job.get("loop_exact", True))
    tail_sec = 0.0 if loop_exact else float(job.get("tail_sec", 0.0))
    norm_db = job.get("normalize_db", -1.0)
    sec_per_beat = 60.0 / max(30.0, min(300.0, bpm))

    emit({"event": "loading_plugin", "instrument": job["instrument"], "vst3_path": job["vst3_path"]})
    plugin = load_plugin(job["vst3_path"])
    preset_path = job.get("preset_path") or ""
    if preset_path and os.path.isfile(preset_path):
        if preset_path.lower().endswith(".vstpreset"):
            plugin.load_preset(preset_path)
        else:
            with open(preset_path, "rb") as pf:
                plugin.raw_state = build_raw_state(pf.read(), plugin.raw_state)

    events = []
    for n in job.get("notes", []):
        t_on = START_PAD + max(0.0, float(n["start_beat"])) * sec_per_beat
        t_off = t_on + max(0.02, float(n["duration_beats"])) * sec_per_beat
        vel = max(1, min(127, int(n.get("velocity", 100))))
        pitch = max(0, min(127, int(n["pitch"])))
        events.append((t_on, 1, Message("note_on", note=pitch, velocity=vel, time=t_on)))
        events.append((t_off, 0, Message("note_off", note=pitch, velocity=0, time=t_off)))
    for cc in job.get("cc_events", []) or []:
        tc = START_PAD + max(0.0, float(cc["beat"])) * sec_per_beat
        events.append((tc, 0, Message("control_change", control=int(cc["cc"]), value=max(0, min(127, int(cc["value"]))), time=tc)))
    events.sort(key=lambda x: (x[0], x[1]))
    messages = [e[2] for e in events]

    render_sec = total_beats * sec_per_beat + tail_sec
    emit({"event": "rendering", "instrument": job["instrument"], "render_sec": round(render_sec, 3)})
    audio = plugin(messages, duration=START_PAD + render_sec, sample_rate=sr, buffer_size=bs, reset=False)

    trim_start = int(round(START_PAD * sr))
    if trim_start < audio.shape[1]:
        audio = audio[:, trim_start:]
    if loop_exact:
        target_frames = int(round(total_beats * sec_per_beat * sr))
        if audio.shape[1] > target_frames:
            audio = audio[:, :target_frames]
        elif audio.shape[1] < target_frames:
            pad = np.zeros((audio.shape[0], target_frames - audio.shape[1]), dtype=audio.dtype)
            audio = np.concatenate([audio, pad], axis=1)

    peak = float(np.max(np.abs(audio)))
    if peak > 1e-4 and norm_db is not None:
        audio = audio * ((10.0 ** (float(norm_db) / 20.0)) / peak)
    fade_frames = int(round(FADE_OUT_MS * sr / 1000.0))
    if 0 < fade_frames < audio.shape[1]:
        audio[:, -fade_frames:] *= np.linspace(1.0, 0.0, fade_frames, dtype=audio.dtype)

    out_wav = job["out_wav_path"]
    os.makedirs(os.path.dirname(os.path.abspath(out_wav)), exist_ok=True)
    with AudioFile(out_wav, "w", sr, audio.shape[0]) as af:
        af.write(audio)
    emit({"event": "track_done", "out_wav_path": out_wav, "duration_sec": round(audio.shape[1] / sr, 4), "peak": round(peak, 4)})

if __name__ == "__main__":
    main()
