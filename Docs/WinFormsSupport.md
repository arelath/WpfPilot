# Design Document: Windows Forms & Hybrid App Support for WpfPilot

## 1. Executive Summary

WpfPilot currently operates as a WPF-exclusive automation testing framework. To expand its capabilities into legacy and enterprise landscapes, this document details the design for adding first-class support for **Windows Forms (WinForms)** and **Hybrid (WPF + WinForms)** applications.

### Core Goals
* **Unified API:** The end-user should write the same test code (`appDriver.GetElement(...)`, `.Click()`, `.Type()`) regardless of whether the target control is WPF or WinForms.
* **Seamless Hybrid Stitching:** Automatically traverse across hybrid boundaries—specifically WPF hosting WinForms via `WindowsFormsHost`, and WinForms hosting WPF via `ElementHost`.
* **Zero-Configuration Bootstrapping:** Automatically detect the application type (WPF, WinForms, or Hybrid) upon injection and load the appropriate handlers.

---

## 2. Architecture Overview

To support both technologies, the system's runtime layer will be abstracted into a framework-agnostic core that delegates specific tasks (node traversal, input simulation, screenshots) to dedicated technology drivers.

```
       +-------------------------------------------------+
       |                  AppDriver (Client)             |
       +-------------------------------------------------+
                                |  (Named Pipe IPC)
                                v
       +-------------------------------------------------+
       |             AppDriverPayload (Server)           |
       +-------------------------------------------------+
                                |
             +------------------+------------------+
             |                                     |
             v                                     v
+--------------------------+           +--------------------------+
|    WPF Driver Engine     |           |    WinForms Driver Engine|
+--------------------------+           +--------------------------+
| - Visual/Logical Trees   |           | - Control Hierarchy      |
| - RenderTargetBitmap     |           | - DrawToBitmap()         |
| - Harmony Input Patches  |           | - Win32 Message Posting  |
+--------------------------+           +--------------------------+
```

---

## 3. Technology Integration & Bootstrapping

### 3.1. Target Detection Modification
In `WpfProcess.cs` (located in both the Injector and Interop projects), modify framework detection to recognize Windows Forms modules alongside WPF:

```csharp
public static string GetSupportedTargetFramework(Process process)
{
    var modules = NativeMethods.GetModules(process);
    bool hasWpf = false;
    bool hasWinForms = false;

    foreach (var module in modules)
    {
        if (module.szModule.StartsWith("wpfgfx_", StringComparison.OrdinalIgnoreCase) ||
            module.szModule.Equals("PresentationFramework.dll", StringComparison.OrdinalIgnoreCase))
        {
            hasWpf = true;
        }
        if (module.szModule.Equals("System.Windows.Forms.dll", StringComparison.OrdinalIgnoreCase) ||
            module.szModule.Equals("System.Windows.Forms.Primitives.dll", StringComparison.OrdinalIgnoreCase))
        {
            hasWinForms = true;
        }
    }

    if (hasWpf && hasWinForms) return "hybrid";
    if (hasWinForms) return "winforms";
    return "netframework"; // Default fallback
}
```

### 3.2. Project Configuration Update (`WpfPilot.csproj`)
Update the framework target to include WinForms compilation symbols so that the payload can interact with WinForms namespaces:

```xml
<PropertyGroup>
  <UseWPF>true</UseWPF>
  <UseWindowsForms>true</UseWindowsForms>
</PropertyGroup>
```

---

## 4. Hybrid Visual Tree Stitching

The most critical task in a hybrid application is creating a single, cohesive tree from two distinct UI architectures.

### 4.1. Finding All Application Roots
We must rewrite `ThreadUtility.FindApplicationRoots()` to scan both the WPF `PresentationSource` and the WinForms `Application.OpenForms` collection:

```csharp
internal class UnifiedAppRoots
{
    public List<object> Roots { get; } = new();
}

// Inside ThreadUtility.cs:
public static UIThreadRunResult RunOnUIThread(Action<UnifiedAppRoots> action)
{
    var unifiedRoots = new UnifiedAppRoots();

    // 1. Gather WPF Roots
    foreach (PresentationSource source in PresentationSource.CurrentSources)
    {
        if (source.RootVisual is Visual visual)
        {
            unifiedRoots.Roots.Add(visual);
        }
    }

    // 2. Gather WinForms Roots (if loaded)
    if (Type.GetType("System.Windows.Forms.Application") is Type winFormsAppType)
    {
        var openFormsProperty = winFormsAppType.GetProperty("OpenForms", BindingFlags.Static | BindingFlags.Public);
        if (openFormsProperty?.GetValue(null) is IList openForms)
        {
            foreach (var form in openForms)
            {
                if (form is not null) unifiedRoots.Roots.Add(form);
            }
        }
    }

    // Fallback to Application.Current if no roots found
    if (unifiedRoots.Roots.Count == 0 && Application.Current is not null)
    {
        unifiedRoots.Roots.Add(Application.Current);
    }

    if (unifiedRoots.Roots.Count > 0)
    {
        // Execute on the main thread (assume first root's dispatcher or current thread)
        action(unifiedRoots);
        return UIThreadRunResult.Finished;
    }

    return UIThreadRunResult.Unable;
}
```

### 4.2. Tree Traversal & Hybrid Bridges
We will introduce two hybrid "bridges" inside `TreeService.GetChildren(object target)` to automatically stitch the tree together when hosting containers are detected:

1. **WinForms hosting WPF (`ElementHost`):**
   When traversing a WinForms `Control`, if its type is `System.Windows.Forms.Integration.ElementHost`, yield its WPF `Child` property as its child.
2. **WPF hosting WinForms (`WindowsFormsHost`):**
   When traversing a WPF `DependencyObject`, if its type is `System.Windows.Forms.Integration.WindowsFormsHost`, yield its WinForms `Child` property as its child.

```csharp
// Inside TreeService.cs:
public IEnumerable GetChildren(object target)
{
    if (target is null) yield break;

    // Bridge 1: WinForms ElementHost (WinForms -> WPF)
    if (target.GetType().FullName == "System.Windows.Forms.Integration.ElementHost")
    {
        var childProp = target.GetType().GetProperty("Child");
        if (childProp?.GetValue(target) is UIElement wpfChild)
        {
            yield return wpfChild;
            yield break;
        }
    }

    // Bridge 2: WPF WindowsFormsHost (WPF -> WinForms)
    if (target.GetType().FullName == "System.Windows.Forms.Integration.WindowsFormsHost")
    {
        var childProp = target.GetType().GetProperty("Child");
        if (childProp?.GetValue(target) is object winFormsChild) // System.Windows.Forms.Control
        {
            yield return winFormsChild;
            yield break;
        }
    }

    // Standard WPF Traversal
    if (target is DependencyObject depObj)
    {
        var childrenCount = VisualTreeHelper.GetChildrenCount(depObj);
        for (var i = 0; i < childrenCount; i++)
        {
            yield return VisualTreeHelper.GetChild(depObj, i);
        }
        yield break;
    }

    // Standard WinForms Traversal
    if (target is System.Windows.Forms.Control winFormsControl)
    {
        foreach (System.Windows.Forms.Control childControl in winFormsControl.Controls)
        {
            yield return childControl;
        }
        yield break;
    }
}
```

---

## 5. Unified Serialization Protocol

To allow the client-side `AppDriver` to communicate without caring about the underlying technology, the JSON payload returned by `GetVisualTreeCommand` must preserve a `Framework` metadata property.

### 5.1. JSON Node Schema
```json
{
  "TargetId": "87a6c5b4-23d1-4e5f-b6a1-c89b740523e1",
  "TypeName": "Button",
  "Framework": "WinForms",
  "ParentId": "11111111-2222-3333-4444-555566667777",
  "ChildIds": [],
  "Properties": {
    "Name": "btnSubmit",
    "Text": "Submit",
    "Visible": true,
    "Enabled": true,
    "Width": 100,
    "Height": 30
  }
}
```

---

## 6. Interaction & Control Mocking

WpfPilot's action commands must branch depending on whether the target element's framework metadata is `WPF` or `WinForms`.

### 6.1. Mouse Clicks (`ClickCommand.cs`)
While WPF clicks require simulating complex route event bubblings through the visual tree, WinForms controls can be clicked reliably using either standard Win32 input injection (which WpfPilot already possesses in the `Keyboard` class) or programmatically invoking events for background execution.

```csharp
private static void ClickWinFormsControl(System.Windows.Forms.Control control, string mouseButton)
{
	control.Focus();

	// For background/headless safety, programmatic execution is preferred:
    if (control is System.Windows.Forms.Button button && mouseButton == "Left")
    {
        button.PerformClick();
        return;
    }

    // Fallback: Invoke WndProc Message Posting
    int msgDown = mouseButton == "Left" ? 0x0201 : 0x0204; // WM_LBUTTONDOWN : WM_RBUTTONDOWN
    int msgUp = mouseButton == "Left" ? 0x0202 : 0x0205;   // WM_LBUTTONUP : WM_RBUTTONUP

    IntPtr handle = control.Handle;
    NativeMethods.PostMessage(handle, (uint)msgDown, IntPtr.Zero, IntPtr.Zero);
    NativeMethods.PostMessage(handle, (uint)msgUp, IntPtr.Zero, IntPtr.Zero);
}
```

### 6.2. Typing (`TypeTextCommand.cs`)
WinForms text entry is straightforward. Once focused, standard Windows `SendKeys` can be used, or the Win32 `WM_SETTEXT` message can be dispatched directly to the control's handle:

```csharp
private static void TypeWinFormsControl(System.Windows.Forms.Control control, string text, bool clearFirst)
{
    control.Focus();
    IntPtr handle = control.Handle;

    if (clearFirst)
    {
        NativeMethods.SendMessage(handle, 0x000C, IntPtr.Zero, Marshal.StringToBSTR(string.Empty)); // WM_SETTEXT
    }

    System.Windows.Forms.SendKeys.SendWait(text);
}
```

### 6.3. Screenshots (`ScreenshotCommand.cs`)
WPF uses a memory-based `RenderTargetBitmap` rendering engine. WinForms cannot use this. Instead, WinForms controls must be captured via `DrawToBitmap` (which is highly reliable and captures hidden or off-screen bounds without screen-scraping artifacts):

```csharp
private static string CaptureWinFormsScreenshot(System.Windows.Forms.Control control)
{
    using (var bitmap = new System.Drawing.Bitmap(control.Width, control.Height))
    {
        control.DrawToBitmap(bitmap, new System.Drawing.Rectangle(0, 0, control.Width, control.Height));
        using (var stream = new MemoryStream())
        {
            bitmap.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
            return Convert.ToBase64String(stream.ToArray());
        }
    }
}
```

---

## 7. Implementation Phases & Roadmap

```
Phase 1: Bootstrapping & Stitching
  - Add WinForms module detection in WpfProcess
  - Implement WPF/WinForms tree traversal stitching (ElementHost/WindowsFormsHost)
  - Output unified hybrid JSON tree to client

Phase 2: Property Mapping & Element API
  - Create WinFormsControlTreeItem representing WinForms nodes
  - Map basic properties (Text, Name, Enabled, Visible, Bounds) to the Unified API

Phase 3: Interaction implementation
  - Implement Click, Focus, and TypeText commands for WinForms targets
  - Implement WinForms DrawToBitmap screenshot capturing

Phase 4: Optimization & Testing
  - Test hybrid application scenarios (e.g. WPF app hosting legacy WinForms user controls)
  - Ensure zero memory leaks on WinForms control destruction
```
