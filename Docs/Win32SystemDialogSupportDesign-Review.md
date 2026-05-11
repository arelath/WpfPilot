# Review: Win32 System Dialog Support Design

## Summary

The design correctly identifies the next gap after native `#32770` message boxes: modern common item dialogs expose much of their usable surface through UI Automation rather than simple child HWNDs. The proposed UIA bridge is the right direction, but the design needs a stronger target model and a more realistic integration with WpfPilot's command pipeline.

## Findings

1. The design treats UIA mostly as a helper behind `NativeWindow`. That is not enough for WpfPilot's existing `GetElement(...).Click().Type().SetProperty()` flow. UIA descendants need stable target IDs and tree nodes, just like WPF, WinForms, and HWND controls.

2. `WM_SETTEXT` is not a reliable "try Win32 first" step for `FileName` on a dialog root. Sending `WM_SETTEXT` to the root changes the dialog caption in some cases and still does not set the DirectUI file-name editor. `FileName` should route directly through UIA.

3. The proposed `Invoke<Element>(x => x.AcceptDialog())` cannot work as written. `Invoke` executes serialized code in the target process against the target object, and a native dialog target is not a client-side `Element`. This needs either a known operation or a client extension that clicks the accepted UIA button.

4. The thread-state note is important but incomplete. Both the one-shot pipe listener and reusable pipe listener should be STA-capable before running UIA work. The current reusable listener starts a background thread without setting apartment state.

5. Patching only `Microsoft.Win32.CommonDialog.ShowDialog` leaves WinForms file/folder dialogs uncovered. Since WpfPilot now supports WinForms, the same pending-state signal should cover `System.Windows.Forms.CommonDialog.ShowDialog` overloads too.

6. Hard-coding only AutomationId `1148` for file name and `1`/`2` for buttons is a good first pass, but the design should state a fallback strategy: try common AutomationIds, then value-capable descendants, and keep localization-sensitive names as last resort only.

7. The test plan should include both internal UIA-tree behavior and an end-to-end common dialog flow from the example app. Message boxes are useful but do not prove DirectUI/common item dialog support.

## Recommendation

Implement UIA as a native target layer underneath dialog roots:

* `NativeWindow` remains the HWND root.
* `NativeAutomationElement` represents UIA descendants with `uia-*` target IDs.
* `TreeService` chooses UIA children for DirectUI/common-dialog roots and Win32 HWND children for simple dialogs.
* Native command handlers support both `hwnd-*` and `uia-*` targets.
* Client convenience APIs use known operations: `HandleFileDialog`, `AcceptDialog`, and `CancelDialog`.

This keeps the public API natural while preserving WpfPilot's existing snapshot, matcher, stale-element, and command-handler structure.
