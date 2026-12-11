# VSTi gemeinsam hinzufügen

Status: VERIFIED_LOCAL / LOCAL_ONLY; keine öffentliche Freigabe.

Der obere Knopf „VSTi hinzufügen…“ und die Einfügeaktion links an den Spuren
verwenden denselben Auswahldialog. Mit Strg + Klick werden einzelne Instrumente,
mit Umschalt + Klick zusammenhängende Bereiche ausgewählt. „Auswahl hinzufügen“
übernimmt die markierten Einträge; „Alle hinzufügen“ übernimmt den gesamten Katalog.
Abbrechen verändert das Projekt nicht.

Jedes Instrument erhält eine eigene Spur in Katalogreihenfolge. Eine ausdrücklich
angesteuerte leere Audiospur wird nur für das erste Instrument verwendet.
Vorhandene Audio- und Instrumentenspuren bleiben erhalten. Der gesamte Import
bildet einen gemeinsamen Rückgängig-/Wiederholen-Schritt. Das Hinzufügen startet
keinen Scan und öffnet keine Pluginfenster.

Automatisierte Prüfung: ContextWorkflowTests, 17 bestanden, 0 fehlgeschlagen
(`dotnet test`, Release, BetaProfile=true). Mehrfachauswahl, Gesamtauswahl, Reihenfolge, leere Auswahl,
Spurerzeugung, Wiederverwendung einer leeren Spur, Erhalt von Audio,
Rückgängig/Wiederholen sowie ungültige Stapel ohne Teiländerungen.
Visuelle GUI-Abnahme und reale Plugin-/Audiogeräteabnahme stehen aus.
