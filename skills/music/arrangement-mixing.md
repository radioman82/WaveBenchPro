# Skill: Arrangement, Mixing & Quality Control

## 1. Arrangement & Dynamic Arc
- Place a clear structural event every 8 to 16 bars (add/remove an element, drum fill, filter sweep, chord variation).
- Keep at most 3–4 simultaneous foreground roles (e.g., drums, bass, harmony/pad, lead/hook).

## 2. Mixing Fundamentals
- **Gain Staging:** Leave ample headroom on individual tracks; target a master pre-limiter peak around `-6` to `-3 dBFS`.
- **Frequency Separation:** High-pass non-bass tracks (pads, leads, hats from 100–250 Hz); align kick and bass rhythmically and spectrally.
- **Stereo Image:** Keep sub-bass, kick, snare core, and main lead centered; spread percussion, arps, pads, and effects across the stereo field.

## 3. Technical Quality Control (via `analyze_audio`, `critique_audio` & `evaluate_mix_quality`)
- **No Clipping:** `clipping_samples == 0` and `peak_dbfs < -0.3 dBFS`.
- **Balanced Loudness:** Genre-appropriate RMS (typically `-16` to `-9 dBFS`).
- **Mono Compatibility:** Positive stereo correlation (`stereo_correlation > 0.2`) without severe phase cancellation.
- **Listening Review:** Technical metrics never replace human listening judgment on groove, hook, and style authenticity.
