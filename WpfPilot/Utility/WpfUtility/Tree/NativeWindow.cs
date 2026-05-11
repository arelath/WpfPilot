namespace WpfPilot.Utility.WpfUtility.Tree;

using System;
using System.Drawing;
using System.Globalization;
using WpfPilot.Utility.WpfUtility.Helpers;

internal sealed class NativeWindow : IStableTargetId
{
	public NativeWindow(IntPtr handle, IntPtr parentHandle)
	{
		HandleValue = handle;
		ParentHandle = parentHandle;
	}

	public IntPtr HandleValue { get; }

	public IntPtr ParentHandle { get; }

	public string TargetId => ToTargetId(HandleValue);

	public string Handle => $"0x{HandleValue.ToInt64():X}";

	public string ClassName => NativeWindowService.GetClassName(HandleValue);

	public int ControlId => NativeWindowService.GetControlId(HandleValue);

	public string Text => NativeWindowService.GetText(HandleValue);

	public string Content => Text;

	public string Name
	{
		get
		{
			var text = Text;
			if (!string.IsNullOrWhiteSpace(text))
				return text;

			var controlId = ControlId;
			return controlId == 0 ? string.Empty : $"CtrlId_{controlId}";
		}
	}

	public bool IsVisible => NativeWindowService.IsWindowVisible(HandleValue);

	public bool Visible => IsVisible;

	public bool IsEnabled => NativeWindowService.IsWindowEnabled(HandleValue);

	public bool Enabled => IsEnabled;

	public int X => GetBounds().X;

	public int Y => GetBounds().Y;

	public int Left => X;

	public int Top => Y;

	public int ActualWidth => GetBounds().Width;

	public int ActualHeight => GetBounds().Height;

	public int Width => ActualWidth;

	public int Height => ActualHeight;

	public bool Exists => NativeWindowService.IsWindow(HandleValue);

	public string MappedTypeName => MapTypeName(ClassName);

	public static bool IsNativeTargetId(string? targetId)
	{
		return targetId is not null
			&& !string.IsNullOrWhiteSpace(targetId)
			&& targetId.StartsWith("hwnd-0x", StringComparison.OrdinalIgnoreCase);
	}

	public static bool TryParseTargetId(string? targetId, out IntPtr handle)
	{
		handle = IntPtr.Zero;
		if (!IsNativeTargetId(targetId))
			return false;

		var hex = targetId!.Substring("hwnd-0x".Length);
		if (!ulong.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rawHandle))
			return false;

		handle = new IntPtr(unchecked((long) rawHandle));
		return true;
	}

	public static string ToTargetId(IntPtr handle)
	{
		return $"hwnd-0x{handle.ToInt64():X16}";
	}

	public static string MapTypeName(string className)
	{
		return className switch
		{
			"#32770" => "Dialog",
			"Button" => "Button",
			"Static" => "TextBlock",
			"Edit" => "TextBox",
			"ComboBox" => "ComboBox",
			"ListBox" => "ListBox",
			"SysListView32" => "ListView",
			"SysTreeView32" => "TreeView",
			_ when string.IsNullOrWhiteSpace(className) => "NativeWindow",
			_ => className,
		};
	}

	private Rectangle GetBounds()
	{
		return NativeWindowService.TryGetBounds(HandleValue, out var bounds)
			? bounds
			: Rectangle.Empty;
	}
}
