"""Persistent JSONL sidecar worker for local CLAP zero-shot audio tagging.

Runs inside an isolated venv (see scripts/Setup-AudioCritic.ps1) so WaveBench Pro
stays free of Python/ML dependencies. Loads the CLAP model once per process and
keeps it warm on CUDA (if available) or CPU.
"""
import argparse
import json
import sys
import traceback


def load_audio(path: str, target_sr: int = 48000):
    import numpy as np
    import soundfile as sf

    data, sr = sf.read(path, dtype="float32", always_2d=True)
    if data.size == 0:
        raise ValueError("Audio file contains no samples.")
    mono = np.mean(data, axis=1)
    if sr != target_sr:
        # Lightweight linear resampling keeps dependencies minimal (no librosa required).
        new_len = max(1, int(round(len(mono) * (target_sr / float(sr)))))
        x_old = np.linspace(0.0, 1.0, num=len(mono), endpoint=False)
        x_new = np.linspace(0.0, 1.0, num=new_len, endpoint=False)
        mono = np.interp(x_new, x_old, mono).astype(np.float32)
    return mono, target_sr


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--model", default="laion/larger_clap_music_and_speech")
    args = parser.parse_args()

    try:
        import numpy as np
        import torch
        from transformers import ClapModel, ClapProcessor
    except Exception as exc:
        print(json.dumps({"event": "fatal", "error": f"Missing CLAP dependencies: {exc}"}), flush=True)
        return 2

    device = "cuda" if torch.cuda.is_available() else "cpu"
    try:
        processor = ClapProcessor.from_pretrained(args.model)
        model = ClapModel.from_pretrained(args.model).to(device)
        model.eval()
    except Exception as exc:
        print(json.dumps({"event": "fatal", "error": f"Failed to load CLAP model '{args.model}': {exc}"}), flush=True)
        return 3

    print(json.dumps({"event": "ready", "model": args.model, "device": device}), flush=True)

    for raw_line in sys.stdin:
        line = raw_line.strip()
        if not line:
            continue
        try:
            req = json.loads(line)
            cmd = req.get("cmd", "score")
            if cmd == "ping":
                print(json.dumps({"ok": True, "model": args.model, "device": device}), flush=True)
                continue
            if cmd == "shutdown":
                print(json.dumps({"ok": True, "shutdown": True}), flush=True)
                return 0

            audio_path = req["audio_path"]
            required_tags = [t.strip() for t in (req.get("required_tags") or []) if t and t.strip()]
            forbidden_tags = [t.strip() for t in (req.get("forbidden_tags") or []) if t and t.strip()]
            all_tags = []
            seen = set()
            for t in required_tags + forbidden_tags:
                key = t.lower()
                if key not in seen:
                    seen.add(key)
                    all_tags.append(t)

            if not all_tags:
                print(json.dumps({
                    "ok": True,
                    "model": args.model,
                    "device": device,
                    "top_matches": [],
                    "forbidden_hits": [],
                    "required_avg": None,
                    "forbidden_avg": None,
                }), flush=True)
                continue

            audio, sr = load_audio(audio_path, target_sr=48000)
            with torch.no_grad():
                audio_inputs = processor(audios=audio, sampling_rate=sr, return_tensors="pt").to(device)
                text_inputs = processor(text=all_tags, return_tensors="pt", padding=True).to(device)
                audio_emb = model.get_audio_features(**audio_inputs)
                text_emb = model.get_text_features(**text_inputs)
                audio_emb = audio_emb / audio_emb.norm(dim=-1, keepdim=True)
                text_emb = text_emb / text_emb.norm(dim=-1, keepdim=True)
                sims = (audio_emb @ text_emb.T).squeeze(0).detach().cpu().numpy().astype(float)

            scores = {tag: float(score) for tag, score in zip(all_tags, sims)}
            ranked = sorted(
                [{"tag": tag, "score": round(score, 4)} for tag, score in scores.items()],
                key=lambda x: x["score"],
                reverse=True,
            )

            req_scores = [scores[t] for t in required_tags if t in scores]
            forb_scores = [scores[t] for t in forbidden_tags if t in scores]
            req_avg = round(float(np.mean(req_scores)), 4) if req_scores else None
            forb_avg = round(float(np.mean(forb_scores)), 4) if forb_scores else None

            forbidden_set = {t.lower() for t in forbidden_tags}
            top_k = ranked[: max(3, min(5, len(ranked)))]
            baseline = req_avg if req_avg is not None else 0.25
            forbidden_hits = [
                item["tag"]
                for item in top_k
                if item["tag"].lower() in forbidden_set and item["score"] >= max(0.20, baseline)
            ]

            print(json.dumps({
                "ok": True,
                "model": args.model,
                "device": device,
                "top_matches": ranked[:8],
                "forbidden_hits": forbidden_hits,
                "required_avg": req_avg,
                "forbidden_avg": forb_avg,
            }), flush=True)
        except Exception as exc:
            print(json.dumps({
                "ok": False,
                "error": str(exc),
                "trace": traceback.format_exc(limit=3),
            }), flush=True)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
