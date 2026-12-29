# Localization Guidelines

All user-facing UI strings in WaveBench Pro are localized exclusively through `.resx` resource files:

- `Resources/Strings.resx` (German, default/invariant)
- `Resources/Strings.en.resx` (English)

## Rules

1. **Semantic keys only:** Name keys `<Area>_<Context>_<Purpose>` (e.g. `Playback_StatusStopped`, `MainWindow_Project_SavedPrefix`, `SampleFactory_Preview`). Hash-suffixed keys (`_<8hex>`) are forbidden.
2. **Use `UiLocalization.GetResource` / `UiLocalization.Format`:** Pass placeholders (`{0}`, `{1:N0}`, etc.) via `UiLocalization.Format` instead of string concatenation or heuristic translation.
3. **Controls switched at runtime:** Use `UiLocalization.ApplyControlResource(element, contentKey, toolTipKey)` — do not pass hardcoded English strings.
4. **Forbidden legacy helpers:** `UiLocalization.T(...)`, local `static string T(...)`, `ApplyControl(...)`, `MenuHeadersEn`, `HookStatusTranslation`, `TranslateStatusText`, `TranslateDynamicStatusText`, and `StatusPrefixesEn` have been removed.
5. **Automated Guards:** `LocalizationTests` enforces:
   - Exact DE/EN key parity and non-empty values
   - Zero hash-suffixed keys
   - Zero hardcoded German umlaut literals in `Content`, `Header`, `Title`, `ToolTip`, or `Text` assignments
   - Zero references to removed legacy helpers
