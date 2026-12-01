# Arbeitsweise bei Tests

- Terminal, vorhandene Test-CLI, xUnit und direkte UI-Automation bevorzugen.
- Maus, Tastatur, Fokus oder Desktop nur mit ausdrücklicher Zustimmung übernehmen. Interaktive Tests gesammelt anbieten und fehlende GUI-Abnahmen ausdrücklich dokumentieren.
- Exklusive Audiogeräte und erhebliche Last vorher ankündigen. Keine 60-Minuten-Tests ohne gesonderten Auftrag.

- Verbindlich: kein Computer Use und keine Fokus-, Maus-, Tastatur- oder Desktopübernahme. GUI-Logik headless/über direkte Produktionspfade prüfen; fehlende visuelle Abnahme offen dokumentieren.
- Die ausdrücklich erlaubte Codex-Implementierung gilt ausnahmsweise nur für Abschluss 09A. Danach entwickelt Hermes; Codex bleibt unabhängiger Prüfer. Auftrag 10 nicht bearbeiten. Keine öffentliche Release-Veröffentlichung.

# Verbindliche Definition of Done (Remote- & Release-Integrität)

- Zustände: `LOCAL_IMPLEMENTED` → `VERIFIED_LOCAL` → `COMMITTED` → `PUSHED_BRANCH` → `REMOTE_VERIFIED` → `MAIN_VERIFIED` (falls freigegeben). `RELEASE_VERIFIED` ausschließlich nach separater Release-Freigabe und Hash-Abgleich des heruntergeladenen Assets.
- Kein Zustand überspringen, keine Erfolgsmeldung ohne Nachweis. Unveröffentlichte Änderungen als `LOCAL_ONLY` bzw. `AWAITING_APPROVAL` kennzeichnen.
- Fehlende Remote-Nachweise (Commit-/Tree-SHA, Blob-Abgleich, frischer Checkout) sind als Blocker zu behandeln; Erfolg darf nicht aus Agententext abgeleitet werden.
