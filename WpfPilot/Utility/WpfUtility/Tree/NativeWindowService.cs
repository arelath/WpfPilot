namespace WpfPilot.Utility.WpfUtility.Tree;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using WpfPilot.Utility.WindowsAPI;

internal static class NativeWindowService
{
	public static IReadOnlyList<NativeWindow> GetRootWindowsForCurrentProcess()
	{
		var processId = Process.GetCurrentProcess().Id;
		return NativeMethods.GetRootWindowsOfProcess(processId)
			.Where(IsNativeDialogRoot)
			.Select(handle => new NativeWindow(handle, IntPtr.Zero))
			.ToArray();
	}

	public static bool HasRootWindowsForCurrentProcess()
	{
		return GetRootWindowsForCurrentProcess().Count > 0;
	}

	public static IReadOnlyList<NativeWindow> GetChildWindows(NativeWindow parent)
	{
		return GetImmediateChildHandles(parent.HandleValue)
			.Where(IsWindow)
			.Select(handle => new NativeWindow(handle, parent.HandleValue))
			.ToArray();
	}

	public static IEnumerable<object> GetChildren(NativeWindow parent)
	{
		var automationChildren = GetAutomationChildren(parent);
		if (automationChildren.Count != 0)
			return automationChildren;

		return GetChildWindows(parent);
	}

	public static IReadOnlyList<NativeAutomationElement> GetAutomationChildren(NativeWindow parent)
	{
		if (!ShouldUseAutomationTree(parent))
			return Array.Empty<NativeAutomationElement>();

		var root = TryGetAutomationElement(parent.HandleValue);
		return root is null ? Array.Empty<NativeAutomationElement>() : GetAutomationChildren(root, parent.HandleValue);
	}

	public static IReadOnlyList<NativeAutomationElement> GetAutomationChildren(NativeAutomationElement parent)
	{
		return GetAutomationChildren(parent.Element, parent.RootHandle);
	}

	public static TreeService? TryCreateTreeService(ISet<string> propNames)
	{
		var roots = GetRootWindowsForCurrentProcess();
		if (roots.Count == 0)
			return null;

		var treeService = new TreeService(new HashSet<string>(propNames));
		var root = roots.Count == 1 ? (object) roots[0] : new NativeWindowAppRoots(roots);
		treeService.Construct(root, null, omitChildren: false);
		return treeService;
	}

	public static bool TrySetText(NativeWindow window, string text)
	{
		if (!window.Exists)
			return false;

		var textPointer = Marshal.StringToHGlobalUni(text);
		try
		{
			User32.SendMessage(window.HandleValue, WindowsMessages.WM_SETTEXT, IntPtr.Zero, textPointer);
			return true;
		}
		finally
		{
			Marshal.FreeHGlobal(textPointer);
		}
	}

	public static bool TrySetText(NativeAutomationElement element, string text)
	{
		return TrySetAutomationValue(element.Element, text);
	}

	public static bool TryGetAutomationValue(NativeAutomationElement element, out string value)
	{
		value = string.Empty;
		if (!TryGetPattern<ValuePattern>(element.Element, ValuePattern.Pattern, out var valuePattern))
			return false;

		try
		{
			value = valuePattern.Current.Value ?? string.Empty;
			return true;
		}
		catch (ElementNotAvailableException)
		{
			return false;
		}
		catch (InvalidOperationException)
		{
			return false;
		}
	}

	public static bool TrySetDialogFileName(NativeWindow window, string fileName)
	{
		var root = TryGetAutomationElement(window.HandleValue);
		if (root is null)
			return false;

		foreach (var candidate in FindFileNameCandidates(root))
		{
			if (TrySetAutomationValue(candidate, fileName))
				return true;
		}

		return false;
	}

	public static void Click(NativeWindow window, string mouseButtonString)
	{
		if (!window.Exists)
			return;

		Focus(window);

		if (mouseButtonString == "Left" && string.Equals(window.ClassName, "Button", StringComparison.OrdinalIgnoreCase))
		{
			var parentHandle = NativeMethods.GetParent(window.HandleValue);
			if (parentHandle != IntPtr.Zero && window.ControlId != 0)
			{
				User32.SendMessage(parentHandle, WindowsMessages.WM_COMMAND, new IntPtr(window.ControlId), window.HandleValue);
				return;
			}

			User32.SendMessage(window.HandleValue, BmClick, IntPtr.Zero, IntPtr.Zero);
			return;
		}

		SendMouseClick(window.HandleValue, mouseButtonString);
	}

	public static bool Click(NativeAutomationElement element, string mouseButtonString)
	{
		if (mouseButtonString != "Left")
			return Focus(element);

		if (TryInvoke(element.Element))
			return true;

		return Focus(element);
	}

	public static bool Focus(NativeWindow window)
	{
		if (!window.Exists)
			return false;

		var rootHandle = GetRootHandle(window);
		if (rootHandle != IntPtr.Zero)
			User32.SetForegroundWindow(rootHandle);

		return User32.SetFocus(window.HandleValue) != IntPtr.Zero;
	}

	public static bool Focus(NativeAutomationElement element)
	{
		try
		{
			element.Element.SetFocus();
			return true;
		}
		catch (ElementNotAvailableException)
		{
			return false;
		}
		catch (InvalidOperationException)
		{
			return false;
		}
	}

	public static bool AcceptDialog(NativeWindow window)
	{
		return InvokeDialogButton(window, AcceptButtonAutomationId, AcceptButtonControlId);
	}

	public static bool CancelDialog(NativeWindow window)
	{
		return InvokeDialogButton(window, CancelButtonAutomationId, CancelButtonControlId);
	}

	public static bool TryGetBounds(IntPtr handle, out Rectangle bounds)
	{
		bounds = Rectangle.Empty;
		if (!NativeMethods.TryGetWindowRect(handle, out var rect))
			return false;

		var width = Math.Max(0, rect.right - rect.left);
		var height = Math.Max(0, rect.bottom - rect.top);
		bounds = new Rectangle(rect.left, rect.top, width, height);
		return true;
	}

	public static bool TryGetBounds(NativeAutomationElement element, out Rectangle bounds)
	{
		bounds = Rectangle.Empty;
		try
		{
			var rect = element.Element.Current.BoundingRectangle;
			if (rect.IsEmpty)
				return false;

			var width = Math.Max(0, (int) Math.Round(rect.Width, MidpointRounding.AwayFromZero));
			var height = Math.Max(0, (int) Math.Round(rect.Height, MidpointRounding.AwayFromZero));
			bounds = new Rectangle(
				(int) Math.Round(rect.Left, MidpointRounding.AwayFromZero),
				(int) Math.Round(rect.Top, MidpointRounding.AwayFromZero),
				width,
				height);
			return true;
		}
		catch (ElementNotAvailableException)
		{
			return false;
		}
		catch (InvalidOperationException)
		{
			return false;
		}
	}

	public static string GetClassName(IntPtr handle)
	{
		return NativeMethods.GetClassName(handle);
	}

	public static string GetText(IntPtr handle)
	{
		return NativeMethods.GetText(handle);
	}

	public static int GetControlId(IntPtr handle)
	{
		return NativeMethods.GetDlgCtrlId(handle);
	}

	public static bool IsWindow(IntPtr handle)
	{
		return NativeMethods.IsWindow(handle);
	}

	public static bool IsWindowVisible(IntPtr handle)
	{
		return NativeMethods.IsWindowVisible(handle);
	}

	public static bool IsWindowEnabled(IntPtr handle)
	{
		return NativeMethods.IsWindowEnabled(handle);
	}

	private static bool IsNativeDialogRoot(IntPtr handle)
	{
		if (!NativeMethods.IsWindow(handle) || !NativeMethods.IsWindowVisible(handle))
			return false;

		var className = NativeMethods.GetClassName(handle);
		if (string.IsNullOrWhiteSpace(className) || IsKnownManagedRootClass(className))
			return false;

		if (string.Equals(className, "#32770", StringComparison.Ordinal))
			return true;

		var style = User32.GetWindowLong(handle, WindowLongParam.GWL_STYLE);
		var isPopup = (style & WindowStyles.WS_POPUP) == WindowStyles.WS_POPUP;
		var hasCaption = (style & WindowStyles.WS_CAPTION) == WindowStyles.WS_CAPTION;
		return isPopup && hasCaption;
	}

	private static bool ShouldUseAutomationTree(NativeWindow window)
	{
		if (!window.Exists)
			return false;

		return GetDescendantHandles(window.HandleValue)
			.Select(NativeMethods.GetClassName)
			.Any(IsDirectUiClass);
	}

	private static bool IsDirectUiClass(string className)
	{
		return className.IndexOf("DirectUI", StringComparison.OrdinalIgnoreCase) >= 0
			|| className.IndexOf("DUIView", StringComparison.OrdinalIgnoreCase) >= 0;
	}

	private static bool IsKnownManagedRootClass(string className)
	{
		return className.StartsWith("HwndWrapper", StringComparison.Ordinal)
			|| className.StartsWith("WindowsForms", StringComparison.Ordinal);
	}

	private static IReadOnlyList<IntPtr> GetImmediateChildHandles(IntPtr parentHandle)
	{
		return GetDescendantHandles(parentHandle)
			.Where(handle => NativeMethods.GetParent(handle) == parentHandle)
			.ToArray();
	}

	private static IReadOnlyList<IntPtr> GetDescendantHandles(IntPtr parentHandle)
	{
		var childHandles = new List<IntPtr>();
		var gcHandle = GCHandle.Alloc(childHandles);
		try
		{
			NativeMethods.EnumChildWindows(parentHandle, EnumChildWindowCallback, (IntPtr) gcHandle);
		}
		finally
		{
			gcHandle.Free();
		}

		return childHandles.ToArray();
	}

	private static bool EnumChildWindowCallback(IntPtr handle, IntPtr lParam)
	{
		var target = ((GCHandle) lParam).Target;
		if (target is not List<IntPtr> childHandles)
			return false;

		if (NativeMethods.IsWindowVisible(handle))
			childHandles.Add(handle);

		return true;
	}

	private static IntPtr GetRootHandle(NativeWindow window)
	{
		var current = window.HandleValue;
		while (current != IntPtr.Zero)
		{
			var parent = NativeMethods.GetParent(current);
			if (parent == IntPtr.Zero)
				return current;

			current = parent;
		}

		return window.HandleValue;
	}

	private static void SendMouseClick(IntPtr handle, string mouseButtonString)
	{
		var downMessage = mouseButtonString == "Left" ? WindowsMessages.WM_LBUTTONDOWN : WindowsMessages.WM_RBUTTONDOWN;
		var upMessage = mouseButtonString == "Left" ? WindowsMessages.WM_LBUTTONUP : WindowsMessages.WM_RBUTTONUP;
		var buttonFlag = mouseButtonString == "Left" ? MkLeftButton : MkRightButton;

		var x = 0;
		var y = 0;
		if (TryGetBounds(handle, out var bounds))
		{
			x = Math.Max(0, bounds.Width / 2);
			y = Math.Max(0, bounds.Height / 2);
		}

		var coordinates = new IntPtr((y << 16) | (x & 0xFFFF));
		User32.PostMessage(handle, downMessage, new IntPtr(buttonFlag), coordinates);
		User32.PostMessage(handle, upMessage, IntPtr.Zero, coordinates);
	}

	private static IReadOnlyList<NativeAutomationElement> GetAutomationChildren(AutomationElement element, IntPtr rootHandle)
	{
		var children = new List<NativeAutomationElement>();
		try
		{
			var walker = TreeWalker.ControlViewWalker;
			var child = walker.GetFirstChild(element);
			while (child is not null)
			{
				children.Add(new NativeAutomationElement(child, rootHandle));
				child = walker.GetNextSibling(child);
			}
		}
		catch (ElementNotAvailableException)
		{
		}
		catch (InvalidOperationException)
		{
		}

		return children;
	}

	private static AutomationElement? TryGetAutomationElement(IntPtr handle)
	{
		try
		{
			return AutomationElement.FromHandle(handle);
		}
		catch (ElementNotAvailableException)
		{
			return null;
		}
		catch (InvalidOperationException)
		{
			return null;
		}
	}

	private static IEnumerable<AutomationElement> FindFileNameCandidates(AutomationElement root)
	{
		foreach (var automationId in FileNameAutomationIds)
		{
			var candidate = FindFirst(root, new PropertyCondition(AutomationElement.AutomationIdProperty, automationId));
			if (candidate is not null)
				yield return candidate;
		}

		foreach (var candidate in FindAll(root, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit)))
		{
			if (IsLikelyFileNameElement(candidate))
				yield return candidate;
		}

		foreach (var candidate in FindAll(root, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ComboBox)))
		{
			if (IsLikelyFileNameElement(candidate))
				yield return candidate;
		}

		var valueCondition = new PropertyCondition(AutomationElement.IsValuePatternAvailableProperty, true);
		foreach (var candidate in FindAll(root, valueCondition).Where(IsVisibleAndEnabled))
			yield return candidate;
	}

	private static bool IsLikelyFileNameElement(AutomationElement element)
	{
		var automationId = ReadCurrent(() => element.Current.AutomationId) ?? string.Empty;
		if (FileNameAutomationIds.Contains(automationId, StringComparer.Ordinal))
			return true;

		var name = ReadCurrent(() => element.Current.Name) ?? string.Empty;
		return name.IndexOf("file name", StringComparison.OrdinalIgnoreCase) >= 0
			|| name.IndexOf("filename", StringComparison.OrdinalIgnoreCase) >= 0;
	}

	private static bool IsVisibleAndEnabled(AutomationElement element)
	{
		return ReadCurrent(() => element.Current.IsEnabled)
			&& !ReadCurrent(() => element.Current.IsOffscreen);
	}

	private static bool TrySetAutomationValue(AutomationElement element, string text)
	{
		if (TryGetPattern<ValuePattern>(element, ValuePattern.Pattern, out var valuePattern))
		{
			try
			{
				if (valuePattern.Current.IsReadOnly)
					return false;

				valuePattern.SetValue(text);
				return true;
			}
			catch (ElementNotAvailableException)
			{
				return false;
			}
			catch (InvalidOperationException)
			{
				return false;
			}
		}

		var valueChild = FindFirst(element, new PropertyCondition(AutomationElement.IsValuePatternAvailableProperty, true));
		return valueChild is not null && TrySetAutomationValue(valueChild, text);
	}

	private static bool InvokeDialogButton(NativeWindow window, string automationId, int controlId)
	{
		var root = TryGetAutomationElement(window.HandleValue);
		if (root is not null)
		{
			var button = FindFirst(root, new AndCondition(
				new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
				new PropertyCondition(AutomationElement.AutomationIdProperty, automationId)));
			if (button is not null && TryInvoke(button))
				return true;
		}

		var childButton = GetChildWindows(window).FirstOrDefault(x => x.ControlId == controlId);
		if (childButton is null)
			return false;

		Click(childButton, "Left");
		return true;
	}

	private static bool TryInvoke(AutomationElement element)
	{
		if (!TryGetPattern<InvokePattern>(element, InvokePattern.Pattern, out var invokePattern))
			return false;

		try
		{
			invokePattern.Invoke();
			return true;
		}
		catch (ElementNotAvailableException)
		{
			return false;
		}
		catch (InvalidOperationException)
		{
			return false;
		}
	}

	private static AutomationElement? FindFirst(AutomationElement root, Condition condition)
	{
		try
		{
			return root.FindFirst(TreeScope.Descendants, condition);
		}
		catch (ElementNotAvailableException)
		{
			return null;
		}
		catch (InvalidOperationException)
		{
			return null;
		}
	}

	private static IEnumerable<AutomationElement> FindAll(AutomationElement root, Condition condition)
	{
		AutomationElementCollection? collection;
		try
		{
			collection = root.FindAll(TreeScope.Descendants, condition);
		}
		catch (ElementNotAvailableException)
		{
			yield break;
		}
		catch (InvalidOperationException)
		{
			yield break;
		}

		foreach (AutomationElement? element in collection)
		{
			if (element is not null)
				yield return element;
		}
	}

	private static bool TryGetPattern<TPattern>(AutomationElement element, AutomationPattern pattern, out TPattern typedPattern)
		where TPattern : class
	{
		typedPattern = null!;
		try
		{
			if (!element.TryGetCurrentPattern(pattern, out var rawPattern) || rawPattern is not TPattern patternValue)
				return false;

			typedPattern = patternValue;
			return true;
		}
		catch (ElementNotAvailableException)
		{
			return false;
		}
		catch (InvalidOperationException)
		{
			return false;
		}
	}

	private static T? ReadCurrent<T>(Func<T> read)
	{
		try
		{
			return read();
		}
		catch (ElementNotAvailableException)
		{
			return default;
		}
		catch (InvalidOperationException)
		{
			return default;
		}
	}

	private const uint BmClick = 0x00F5;
	private const int MkLeftButton = 0x0001;
	private const int MkRightButton = 0x0002;
	private const string AcceptButtonAutomationId = "1";
	private const string CancelButtonAutomationId = "2";
	private const int AcceptButtonControlId = 1;
	private const int CancelButtonControlId = 2;
	private static readonly string[] FileNameAutomationIds = { "1148", "1001", "FileNameControlHost" };
}
