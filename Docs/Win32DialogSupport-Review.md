# Review: Win32 Dialog Support Design

## Summary

The current `Win32DialogSupport.md` identifies the right problem: native modal dialogs can block WPF/WinForms UI-thread traversal while still being reachable through HWND APIs. The broad direction is sound, but the implementation plan needs to align more closely with WpfPilot's current command pipeline, target ID protocol, and existing WinForms support.

## Findings

1. The design treats `MessageBox.Show()` like WPF `Window.ShowDialog()`, but the current payload only patches `Window.ShowDialog`. Native `MessageBox.Show()` will not set `AppHooks.ShowDialogCalled`; it is only detected today by the generic command timeout path.

2. The proposed `hwnd-*` target IDs are incompatible with the current server-side command handlers, which parse every targeted command as a `Guid`. This is fixable, but it must be an explicit protocol change: target resolution needs to accept both object-backed GUIDs and native HWND IDs.

3. The UI-thread timeout fallback is too late and too narrow. Waiting for the full command timeout before native traversal makes `GetElement(..., timeoutMs: 5000)` spend most of its budget waiting on a blocked dispatcher. The payload should preflight visible native dialogs before scheduling UI-thread work, and should poll for native dialogs while a UI command is pending.

4. The design says to filter WPF/WinForms roots with `HwndSource.FromHwnd()` and `Control.FromHandle()`. That is risky from the background IPC thread and can misclassify handles. A safer first pass is to enumerate visible top-level windows for the process and include dialog-shaped roots, especially `#32770`, while excluding known managed root class families.

5. `EnumChildWindows` enumerates descendants, not only immediate children. A tree builder must filter by `GetParent(child) == parent` to preserve parent/child relationships.

6. `WM_SETTEXT` should not use `Marshal.StringToBSTR`. `WM_SETTEXT` expects a pointer to a null-terminated string buffer; `StringToHGlobalUni` is the safer shape for Unicode text.

7. The UIAutomation fallback for Vista-style file dialogs is a large second feature. It should be documented as a later phase, not part of the initial MessageBox/legacy `#32770` implementation.

8. The design does not call out tests. The implementation needs at least one integration test that opens the existing example app's `MessageBox`, discovers its text/buttons, clicks a native button, and verifies the WPF UI resumes.

## Recommendation

Ship a smaller V2 first: in-process visible HWND dialog discovery, deterministic `hwnd-*` target IDs, native tree serialization through the existing `TreeService`, and native handling for `GetVisualTree`, `FindElement`, `Click`, `Focus`, `TypeText`, `SetProperty`, and screenshots. Defer out-of-process COM file dialogs and broad UIAutomation bridging until the core native modal path is stable.
