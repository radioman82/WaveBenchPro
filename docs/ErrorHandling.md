# Error Handling Guidelines

This document defines the repository policy for `catch` blocks across WaveBench Pro (especially plugin, audio, MCP, and UI code).

## Rules

1. **Never swallow unexpected exceptions with an empty `catch { }` block** in `Vst/`, `Ui/`, `Mcp/`, or `Audio/`.
   - Use `AppDialog.TraceCatch(ex, "<Class>.<Method>[.<Step>]")` so failures remain visible in trace diagnostics without spamming modal popups.
   - In user-initiated workflows, also surface a concise status message (`HintText` / status label) or `AppDialog.ShowWarning`/`ShowError` where appropriate.
2. **Expected exceptions may remain empty only when specifically typed:**
   - Temporary file cleanup: `catch (IOException) { }` / `catch (UnauthorizedAccessException) { }`
   - Optional/missing files during best-effort scans: `catch (FileNotFoundException) { }` / `catch (DirectoryNotFoundException) { }`
   - User-triggered cancellation: `catch (OperationCanceledException) { }`
   - Best-effort shell dialog hints or JSON metadata parsing: `catch (ArgumentException) { }` / `catch (JsonException) { }`
3. **Teardown / `Dispose` paths** must still catch failures so cleanup continues safely, but every untyped catch calls `AppDialog.TraceCatch(ex, context)`.
4. **Automated Guard:** `ErrorHandlingTests.NoEmptyUntypedCatchBlocksInCoreDirectories` fails CI if any untyped empty `catch { }` or `catch (Exception) { }` block is introduced in `Vst/*.cs`, `Ui/*.cs`, `Mcp/*.cs`, or `Audio/*.cs`.
