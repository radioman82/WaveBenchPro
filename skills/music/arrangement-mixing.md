# Skill: Arrangement, Mixing & Qualitätskontrolle

## 1. Arrangement & Dynamikbogen
- Alle 8 bis 16 Takte ein klares Ereignis setzen (Element hinzu/weg, Fill, Filterfahrt, Akkordvariation).
- Maximal 3–4 gleichzeitige Hauptrollen im Vordergrund (z. B. Drums, Bass, Harmonie/Pad, Lead/Hook).

## 2. Mixing-Grundregeln
- **Gain Staging:** Einzelspuren mit ausreichend Headroom mischen; Summe vor Limiter bei ca. `-6` bis `-3 dBFS` Peak.
- **Frequenztrennung:** Hochpassfilter auf nicht-tiefe Spuren (Pads, Leads, Hats ab 100–250 Hz); Bass und Kick zeitlich/spektral abstimmen.
- **Panorama:** Sub-Bass, Kick, Snare-Kern und Haupt-Lead zentral; Percussion, Arps, Pads und Effekte gestaffelt im Stereobild.

## 3. Technische Qualitätskontrolle (via `analyze_audio` & `evaluate_mix_quality`)
- **Kein Clipping:** `clipping_samples == 0` und `peak_dbfs < -0.3 dBFS`.
- **Ausgewogene Lautheit:** Genre-typischer RMS (meist `-16` bis `-9 dBFS`).
- **Monokompatibilität:** Positive Stereokorrelation (`stereo_correlation > 0.2`), keine starken Auslöschungen.
- **Hörbewertung:** Technische Messwerte ersetzen kein menschliches Hörurteil zu Groove, Hook und Stiltreue (`CreativeQualityControl`).
