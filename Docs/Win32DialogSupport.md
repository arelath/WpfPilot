# Design Document: Win32 Dialog & MessageBox Support for WpfPilot

## 1. Executive Summary

While WPF and WinForms cover the primary application surface, modern enterprise apps frequently rely on native Win32 dialogs—most notably `MessageBox.Show()`, `OpenFileDialog`, `SaveFileDialog`, and legacy `#32770` dialog prompts. 

These windows are **unmanaged HWNDs** and exist outside the WPF/WinForms visual trees. Furthermore, because they are modal, they **block the main UI thread**, rendering standard WPF dispatcher-based tree traversal frozen until the dialog is closed. 

This design document outlines the strategy for extending WpfPilot to detect, map, and interact with native Win32 dialogs and their child controls, completely bypassing the blocked UI thread.

---

## 2. Solving the Modal Thread-Block (The "Hang" Problem)

When an application calls `MessageBox.Show()`, the WPF `Dispatcher` is blocked in a native message loop. If WpfPilot attempts to run `GetVisualTree` via `Dispatcher.Invoke()`, the test suite will hang and timeout.

### 2.1. Dual-Mode IPC Processing
To solve this, the `AppDriverPayload` IPC listener (which already runs on a background thread) must dynamically detect if the UI thread is blocked. 

```csharp
// Inside AppDriverPayload.cs
internal static async Task<UIThreadRunResult> ProcessCommandWithUiAsync(...)
{
    // ... existing WPF dispatch logic ...
    
    // Add a check: if the UI thread doesn't respond within 200ms, assume a native 
    // modal dialog is blocking it. Fall back to purely native Win32 tree traversal 
    // running directly on the background IPC thread.
    var uiTask = RunOnUIThreadAsync(...);
    var timeoutTask = Task.Delay(200);
    
    var completed = await Task.WhenAny(uiTask, timeoutTask);
    
    if (completed == timeoutTask)
    {
        // UI thread is blocked! Execute pure Win32 Traversal on background thread.
        return ExecuteNativeWin32Command(command);
    }
    
    return await uiTask;
}
```

---

## 3. Native Tree Traversal & Stitching

Instead of looking at `PresentationSource` or `Application.OpenForms`, we will use the Win32 `EnumThreadWindows` API to find all top-level HWNDs owned by the process, and `EnumChildWindows` to build the hierarchy.

### 3.1. Identifying Native Roots
We filter out HWNDs that belong to WPF (`HwndSource`) or WinForms (`Control.FromHandle`). Whatever is left is a native Win32 window (like a MessageBox).

```csharp
public static List<IntPtr> GetNativeDialogRoots(int processId)
{
    var nativeRoots = new List<IntPtr>();
    
    // Enumerate all windows for the current process
    foreach (IntPtr hwnd in NativeMethods.GetRootWindowsOfProcess(processId))
    {
        // Skip invisible windows
        if (!NativeMethods.IsWindowVisible(hwnd)) continue;

        // Skip WPF windows
        if (HwndSource.FromHwnd(hwnd) != null) continue;

        // Skip WinForms windows (if WinForms is loaded)
        if (IsWinFormsHandle(hwnd)) continue;

        nativeRoots.Add(hwnd);
    }
    
    return nativeRoots;
}
```

### 3.2. Mapping Win32 Controls to Unified Nodes
We recursively map native child HWNDs into WpfPilot's unified JSON schema. The `TargetId` will simply be a hash or string representation of the `HWND` pointer (e.g., `"hwnd-0x00A123B"`).

```csharp
private static Dictionary<string, object> MapHwndToNode(IntPtr hwnd, IntPtr parentHwnd)
{
    string className = NativeMethods.GetClassName(hwnd); // e.g., "Button", "Static", "Edit"
    string text = NativeMethods.GetText(hwnd);
    int ctrlId = NativeMethods.GetDlgCtrlID(hwnd); // 1 = OK, 2 = Cancel, etc.

    // Map Win32 classes to generic UI concepts so WpfPilot's finders work out-of-the-box
    string mappedTypeName = className switch
    {
        "Button" => "Button",
        "Static" => "TextBlock",
        "Edit" => "TextBox",
        "#32770" => "Dialog",
        _ => className
    };

    return new Dictionary<string, object>
    {
        ["TargetId"] = $"hwnd-{hwnd.ToInt64()}",
        ["TypeName"] = mappedTypeName,
        ["Framework"] = "Win32",
        ["ParentId"] = parentHwnd == IntPtr.Zero ? null : $"hwnd-{parentHwnd.ToInt64()}",
        ["ChildIds"] = GetChildHwnds(hwnd).Select(h => $"hwnd-{h.ToInt64()}").ToArray(),
        ["Properties"] = new Dictionary<string, object>
        {
            ["Name"] = $"CtrlId_{ctrlId}", // Fallback name
            ["Text"] = text,
            ["Content"] = text, // Duplicate for ease of querying
            ["IsVisible"] = NativeMethods.IsWindowVisible(hwnd),
            ["IsEnabled"] = NativeMethods.IsWindowEnabled(hwnd),
            ["ControlId"] = ctrlId
        }
    };
}
```

---

## 4. Interacting with Win32 HWNDs

Since we are on a background thread and the UI thread is blocked, we cannot use WPF's `RaiseEvent` or Harmony patches. We must use standard Win32 Message passing (`SendMessage` / `PostMessage`).

### 4.1. Clicking a Native Button (e.g., MessageBox "OK")
```csharp
private static void ClickNativeButton(IntPtr hwnd)
{
    // BM_CLICK (0x00F5) simulates the user clicking a button.
    // We use PostMessage so we don't block the IPC thread waiting for the dialog 
    // to close and process the click result.
    const uint BM_CLICK = 0x00F5;
    NativeMethods.PostMessage(hwnd, BM_CLICK, IntPtr.Zero, IntPtr.Zero);
}
```

### 4.2. Typing in a Native Prompt (e.g., File Dialog File Name)
```csharp
private static void TypeNativeText(IntPtr hwnd, string text)
{
    // WM_SETTEXT (0x000C) directly sets the text of an Edit control
    const uint WM_SETTEXT = 0x000C;
    IntPtr textPtr = Marshal.StringToBSTR(text);
    try
    {
        NativeMethods.SendMessage(hwnd, WM_SETTEXT, IntPtr.Zero, textPtr);
    }
    finally
    {
        Marshal.FreeBSTR(textPtr);
    }
}
```

---

## 5. End-User API Experience

The beauty of this design is that the end-user API requires **zero changes**. WpfPilot's standard finding and interacting methods simply "just work" against a `MessageBox`.

### Example Test Case:

```csharp
// The app opens a MessageBox...
appDriver.GetElement(x => x["Name"] == "OpenMessageBoxButton").Click();

// Wait for the native dialog to appear. WpfPilot seamlessly traverses the Win32 HWNDs.
var dialog = appDriver.GetElement(x => x.TypeName == "Dialog", timeoutMs: 5000);

// Validate the message box text (Win32 'Static' control mapped to 'TextBlock')
dialog.Assert(x => x.Child.Any(c => c["Text"] == "Do you want to save changes?"));

// Click the "Yes" button (Control ID 6 / Win32 'Button')
appDriver.GetElement(x => x.TypeName == "Button" && x["Text"] == "&Yes").Click();

// The dialog closes, the UI thread unblocks, and the next command seamlessly 
// switches back to standard WPF execution!
appDriver.GetElement(x => x["Name"] == "StatusLabel").Assert(x => x["Text"] == "Saved");
```

---

## 6. Edge Cases & Limitations

1. **Out-of-Process Dialogs (COM)**: Modern `OpenFileDialog` and `SaveFileDialog` (since Vista) often run as out-of-process COM objects (using the `IFileDialog` interface). `EnumChildWindows` will not see the contents of these dialogs.
   * *Mitigation*: The `AppDriver` payload will automatically detect `#32770` dialogs that lack standard child HWNDs, and can fallback to injecting UIAutomation (`System.Windows.Automation`) queries specifically localized to that window handle to fulfill the snapshot request.
2. **Handle Re-use**: HWNDs are recycled by Windows. WpfPilot's `TargetId` caching must be invalidated aggressively when dealing with `hwnd-` prefixed IDs. Native nodes should be marked in the payload as `Cache=False` so the client always fetches fresh HWNDs on every action.