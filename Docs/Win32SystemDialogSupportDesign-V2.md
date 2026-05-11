# Design Document V2: System Dialog Support in WpfPilot

## Goals

Support modern Windows system dialogs, especially WPF and WinForms `OpenFileDialog`/`SaveFileDialog`, without blocking on the managed UI thread and without exposing OS-specific UIA details to most test authors.

The target user flow should be:

```csharp
appDriver.GetElement(x => x["Name"] == "OpenFileDialogButton").Click();
appDriver.HandleFileDialog(filePath);
appDriver.GetElement(x => x["Name"] == "EventDisplay" && x["Text"].Contains(filePath));
```

## Target Model

WpfPilot uses two native target layers:

* `hwnd-*`: top-level native windows and traditional child HWND controls.
* `uia-*`: UI Automation descendants under native dialog roots.

`NativeWindow` remains the root representation for visible in-process dialog HWNDs. `NativeAutomationElement` wraps `System.Windows.Automation.AutomationElement` descendants and exposes stable IDs derived from the dialog root HWND and UIA runtime ID.

## Tree Construction

`TreeService.GetChildren` chooses children by dialog type:

* Simple dialogs such as message boxes continue to use `EnumChildWindows`.
* Dialog roots with DirectUI/common-dialog descendants use `TreeWalker.ControlViewWalker` and emit UIA nodes.

UIA nodes expose these properties when requested: `Name`, `Text`, `Content`, `AutomationId`, `ClassName`, `ControlType`, `LocalizedControlType`, `IsEnabled`, `IsVisible`, `ActualWidth`, `ActualHeight`, `X`, and `Y`.

UIA control types map to WpfPilot-friendly `TypeName` values: `Button`, `TextBox`, `ComboBox`, `ListBox`, `ListView`, `TreeView`, `TextBlock`, `Dialog`, or the localized/control type name as fallback.

## Command Behavior

Native command handling accepts both `hwnd-*` and `uia-*` target IDs.

Supported commands:

* `FindElement`/`GetVisualTree`: include UIA descendants for system dialogs.
* `Click`: use `InvokePattern` for UIA buttons, then Win32 fallback for HWND buttons.
* `Focus`: call UIA `SetFocus` or Win32 `SetFocus`.
* `TypeText`: use `ValuePattern.SetValue` for UIA value controls.
* `SetProperty`: support `Text`, `Content`, `Value`, and `FileName`.
* `KnownOperation`: add `AcceptDialog` and `CancelDialog`.
* `Screenshot`: capture UIA element bounds through the existing GDI screen-capture path.

`FileName` is special: it should not send `WM_SETTEXT` to the dialog root. It searches the UIA dialog for known file-name controls (`1148`, `1001`, and value-capable edit/combo descendants) and sets the value via `ValuePattern`.

## Modal Detection

Patch both WPF and WinForms common dialog show paths:

* `Microsoft.Win32.CommonDialog.ShowDialog(...)`
* `System.Windows.Forms.CommonDialog.ShowDialog(...)`

Both the normal pipe listener and reusable pipe listener should run on STA background threads so UIA work can run safely while the main UI thread is blocked in the system dialog.

## Client API

Add `SystemDialogExtensions`:

* `HandleFileDialog(filePath, timeoutMs = 10000)`
* `AcceptDialog(timeoutMs = 10000)`
* `CancelDialog(timeoutMs = 10000)`

The extensions should rely on `Element.SetProperty("FileName", ...)` and `Element.AcceptDialog()`/`Element.CancelDialog()` rather than OS-localized button text.

## Tests

Add an example-app button that opens a WPF `OpenFileDialog` and records the selected file. Cover:

* UIA target ID and property mapping.
* Setting a file name through a dialog root.
* Accept/cancel known operations.
* End-to-end `HandleFileDialog` against the example app.
