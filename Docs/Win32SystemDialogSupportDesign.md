# Design Document: System Dialog Support in WpfPilot

## 1. Objective
Enable WpfPilot to seamlessly detect, inspect, and interact with OS-level System Dialogs triggered by the target application. This primarily includes Common Item Dialogs like `OpenFileDialog`, `SaveFileDialog`, `FolderBrowserDialog`, and standard system message boxes.

## 2. Background & Current State
Currently, WpfPilot excels at interacting with WPF and WinForms managed visual trees. 
When a blocking dialog opens, WpfPilot handles thread-blocking via `AppHooks.PatchWindowShowDialog` and the `UIThreadRunResult.Pending` state. It also features a rudimentary `NativeWindowService` that can discover `#32770` (Win32 Dialog) roots and perform basic `SendMessage` text setting and clicking.

**The Problem:**
Modern Windows Common File Dialogs (Vista and later) do not use standard Win32 child controls for their internal layout. They use `DirectUIHWND`. Consequently, the current `NativeWindowService.TrySetText` (which relies on `WM_SETTEXT`) and `NativeWindowService.Click` fail to interact with the "File Name" text box and the "Open/Save" buttons inside these dialogs.

## 3. Proposed Architecture
To support System Dialogs robustly, WpfPilot will introduce a **UI Automation (UIA) Bridge** specifically tailored for native system dialogs, integrating it seamlessly into the existing `TreeService` and `Element` APIs.

### Key Components:
1.  **UIA Native Window Wrapper:** Extend the existing `NativeWindow` class to utilize `System.Windows.Automation` (UIA) when interacting with known system dialogs, falling back to Win32 APIs for simple dialogs.
2.  **Thread Unblocking:** Ensure UIA calls are made from the background IPC thread (which is already an STA thread or can be configured as one) while the main WPF Dispatcher is blocked by the dialog's message loop.
3.  **High-Level Convenience API:** Provide extension methods on `AppDriver` to abstract the complexity of interacting with file dialogs.

---

## 4. Detailed Design & Implementation Steps

### Phase 1: Expanding `NativeWindowService` with UI Automation (UIA)
WpfPilot should reference `UIAutomationClient` and `UIAutomationTypes`. When a `#32770` class window is detected, WpfPilot will wrap it in a UIA element.

Update `NativeWindow.cs` and `NativeWindowService.cs`:

```csharp
// Inside NativeWindowService.cs
using System.Windows.Automation;

public static bool TrySetDialogText(NativeWindow window, string text)
{
    // 1. Try Win32 first (for older or simple dialogs)
    if (TrySetText(window, text)) return true;

    // 2. Fallback to UIA for DirectUI Common File Dialogs
    var dialogElement = AutomationElement.FromHandle(window.HandleValue);
    
    // In Open/Save dialogs, the File Name box typically has AutomationId "1148" or "1001"
    var fileNameBox = dialogElement.FindFirst(TreeScope.Descendants, 
        new PropertyCondition(AutomationElement.AutomationIdProperty, "1148"));
        
    if (fileNameBox != null && fileNameBox.TryGetCurrentPattern(ValuePattern.Pattern, out var valuePattern))
    {
        ((ValuePattern)valuePattern).SetValue(text);
        return true;
    }
    return false;
}

public static bool TryClickDialogButton(NativeWindow window, DialogButton buttonType)
{
    var dialogElement = AutomationElement.FromHandle(window.HandleValue);
    
    // IDOK = "1", IDCANCEL = "2"
    string automationId = buttonType == DialogButton.Ok ? "1" : "2";
    
    var button = dialogElement.FindFirst(TreeScope.Descendants, 
        new PropertyCondition(AutomationElement.AutomationIdProperty, automationId));
        
    if (button != null && button.TryGetCurrentPattern(InvokePattern.Pattern, out var invokePattern))
    {
        ((InvokePattern)invokePattern).Invoke();
        return true;
    }
    return false;
}
```

### Phase 2: Updating the Command Handlers
Currently, `ProcessCommandWithUiAsync` in `AppDriverPayload.cs` handles native commands when the UI thread is `Pending` (blocked). 

Modify `SetPropertyCommand` and `ClickCommand` to leverage the new UIA methods for Native Windows:

```csharp
// Inside SetPropertyCommand.cs
private static void SetNativeProperty(NativeWindow nativeWindow, string propertyName, object? arg)
{
    if (propertyName is "Text" or "Content" or "FileName")
    {
        // Now uses UIA under the hood if Win32 fails
        NativeWindowService.TrySetDialogText(nativeWindow, arg?.ToString() ?? string.Empty);
        return;
    }
    // ...
}
```

### Phase 3: Client-Side API (`AppDriver` Extensions)
Navigating the visual tree of a native dialog using `GetElement(x => x["AutomationId"] == "1148")` is tedious and exposes internal OS implementation details to the test author. 

Create a strongly-typed extension class `SystemDialogExtensions` in the `WpfPilot` client project.

```csharp
namespace WpfPilot;

public static class SystemDialogExtensions
{
    /// <summary>
    /// Waits for an OpenFileDialog or SaveFileDialog, enters the file path, and clicks OK/Save.
    /// </summary>
    public static AppDriver HandleFileDialog(this AppDriver appDriver, string filePath, int timeoutMs = 10_000)
    {
        // 1. Wait for the dialog to appear (Native #32770 window)
        var dialog = appDriver.GetElement(x => x.TypeName == "Dialog", timeoutMs);

        // 2. Set the file path (handled by UIA bridge in payload)
        dialog.SetProperty("FileName", filePath);

        // 3. Click the OK/Open/Save button (AutomationId "1")
        // We can expose a virtual property or known operation for this
        dialog.Invoke<Element>(x => x.AcceptDialog());

        return appDriver;
    }
    
    /// <summary>
    /// Dismisses a system message box or dialog by clicking Cancel or No.
    /// </summary>
    public static AppDriver CancelDialog(this AppDriver appDriver, int timeoutMs = 10_000)
    {
        var dialog = appDriver.GetElement(x => x.TypeName == "Dialog", timeoutMs);
        dialog.Invoke<Element>(x => x.CancelDialog());
        return appDriver;
    }
}
```

To support the `Invoke` mapping above, update `KnownOperationCommand.cs` to handle `"AcceptDialog"` and `"CancelDialog"` operations specifically for `NativeWindow` targets by utilizing the UIA bridge.

### Phase 4: Patching `ShowDialog` for Non-WPF Windows
WpfPilot currently patches `Window.ShowDialog`. However, `OpenFileDialog` inherits from `Microsoft.Win32.CommonDialog`, not `Window`.

To ensure WpfPilot accurately enters the `Pending` state when a file dialog opens, add a Harmony patch for `CommonDialog`:

```csharp
[HarmonyPatch(typeof(Microsoft.Win32.CommonDialog), "ShowDialog", new Type[] { typeof(Window) })]
[HarmonyPatch(typeof(Microsoft.Win32.CommonDialog), "ShowDialog", new Type[] { })]
public static class PatchCommonDialogShowDialog
{
    public static bool Prefix()
    {
        AppHooks.ShowDialogCalled = true;
        return true;
    }
}
```

---

## 5. Alternative Approaches Considered

### 1. FlaUI Integration
**Idea:** Bundle `FlaUI.UIA3` into the Payload to handle all Native Windows.
**Why it was rejected:** WpfPilot aims to be extremely fast, lightweight, and focused. Bringing in the entirety of FlaUI adds massive dependency bloat. Utilizing the built-in `System.Windows.Automation` is sufficient for the narrow scope of File/System dialogs.

### 2. Pure Win32 Hooks (CBT Hooks / WH_CALLWNDPROC)
**Idea:** Intercept window creation messages to hijack dialogs before they render.
**Why it was rejected:** Highly invasive, triggers antivirus software, and does not solve the `DirectUIHWND` interaction problem, as those controls still ignore `WM_SETTEXT`.

---

## 6. Risks and Mitigations

| Risk | Mitigation |
| :--- | :--- |
| **OS Localization:** Button names change based on OS language (e.g., "Open" vs "Abrir"). | **Rely on AutomationId.** UIA `AutomationId` for common dialog buttons is standardized by Microsoft (`1` for OK, `2` for Cancel) across all languages. |
| **STA Thread Requirement:** UIA calls must be made from a Single-Threaded Apartment. | The WpfPilot Named Pipe listener thread handles native commands while the UI thread is blocked. We must ensure `ReusablePipeSession` initializes its thread with `.SetApartmentState(ApartmentState.STA)`. |
| **Process Elevation:** Interacting with UIA might fail if the target app is elevated and WpfPilot is not. | WpfPilot's `Injector.cs` already checks `NativeMethods.IsProcessElevated` and restarts the injector with `runas`. This mitigates UIA permission issues. |
| **New Dialog Styles (Windows 11):** Microsoft occasionally updates common dialogs. | The UIA Tree for File Dialogs has remained stable since Vista. If Windows 11 completely rewrites them, the UIA `PropertyCondition` logic in `NativeWindowService` can be updated with graceful fallbacks. |

## 7. Delivery Plan
1. **Core UIA Bridge:** Add `System.Windows.Automation` to Payload. Update `NativeWindowService` to use it for Text and Click.
2. **Harmony Patch:** Add `CommonDialog.ShowDialog` to `AppHooks.cs`.
3. **Thread Validation:** Verify that `CommandLoop` thread is STA.
4. **Client API:** Add `SystemDialogExtensions` to the Client library.
5. **Tests:** Add a button to `WpfPilot.ExampleApp` that opens an `OpenFileDialog`, and write an End-to-End test validating `HandleFileDialog()`.