# Design Document V2: Native Win32 Dialog Support

## Goals

WpfPilot should discover and drive in-process native Win32 dialogs, especially WPF/WinForms `MessageBox.Show()` and legacy `#32770` dialogs, while the managed UI thread is blocked in a modal native loop.

The public automation flow should remain natural:

```csharp
appDriver.GetElement(x => x["Name"] == "OpenMessageBoxButton").Click();
appDriver.GetElement(x => x.TypeName == "Button" && x["ControlId"] == 6).Click();
```

## Protocol Shape

Native nodes use string target IDs:

```text
hwnd-0x00000000001A052E
```

Existing WPF and WinForms nodes keep their object-backed GUID IDs. Server-side target resolution accepts both ID formats. `hwnd-*` IDs are deliberately not cached as managed object identity; every command rebuilds a fresh HWND tree and resolves the handle again.

## Runtime Flow

1. Immediate commands still run without UI access.
2. Before scheduling a dispatcher/control invoke, the payload checks for visible native dialog roots in the current process.
3. If the command can be handled natively, the payload builds a native `TreeService` and processes the command on the IPC worker thread.
4. If no native preflight applies, the command runs through the normal WPF/WinForms UI-thread path.
5. While the UI-thread command is pending, a watcher polls for either `Window.ShowDialog()` or a visible native dialog. If one appears, the payload returns `PendingResult` or processes the command natively when possible.

This avoids spending the full command timeout waiting on a blocked dispatcher.

## Native Tree

The native tree is represented by `NativeWindow` targets and `NativeWindowTreeItem` nodes. Roots are visible top-level process windows that look dialog-like:

* class name `#32770`, or
* visible popup/caption windows that are not known WPF/WinForms root HWND classes.

Children are discovered with `EnumChildWindows` and filtered with `GetParent(child) == parent` so the serialized tree remains hierarchical.

Native class names map to WpfPilot-friendly type names:

| Win32 class | TypeName |
| --- | --- |
| `#32770` | `Dialog` |
| `Button` | `Button` |
| `Static` | `TextBlock` |
| `Edit` | `TextBox` |
| `ComboBox` | `ComboBox` |
| other | class name |

Common properties are exposed directly: `Name`, `Text`, `Content`, `ClassName`, `Handle`, `ControlId`, `IsVisible`, `IsEnabled`, `Visible`, `Enabled`, `ActualWidth`, `ActualHeight`, `X`, and `Y`.

## Native Commands

Supported native commands:

* `GetVisualTree` and `FindElement`: build a native snapshot and use the existing matcher path.
* `Click`: use `BM_CLICK` for buttons, then mouse down/up messages as fallback.
* `Focus`: bring the native root forward and focus the target HWND.
* `TypeText`: send `WM_SETTEXT` to the target HWND.
* `SetProperty`: support `Text` and `Content` through `WM_SETTEXT`.
* `Screenshot`: capture the HWND bounds with GDI screen capture.

Unsupported commands keep returning normal errors or pending results. Managed `Invoke` and routed events remain WPF/WinForms-only.

## Deferred Work

Out-of-process file dialogs and shell-hosted picker surfaces should be handled in a later UIAutomation-focused phase. That work needs separate discovery, process-boundary, and targeting rules.
