namespace WpfPilot.Utility.WpfUtility.Tree;

using System;
using System.Globalization;
using System.Linq;
using System.Windows.Automation;
using WpfPilot.Utility.WpfUtility.Helpers;
using Drawing = System.Drawing;

internal sealed class NativeAutomationElement : IStableTargetId
{
	public NativeAutomationElement(AutomationElement element, IntPtr rootHandle)
	{
		Element = element ?? throw new ArgumentNullException(nameof(element));
		RootHandle = rootHandle;
		TargetId = CreateTargetId(rootHandle, element);
	}

	public AutomationElement Element { get; }

	public IntPtr RootHandle { get; }

	public string TargetId { get; }

	public string AutomationId => ReadCurrent(() => Element.Current.AutomationId) ?? string.Empty;

	public string ClassName => ReadCurrent(() => Element.Current.ClassName) ?? string.Empty;

	public string Name => ReadCurrent(() => Element.Current.Name) ?? string.Empty;

	public string Text => NativeWindowService.TryGetAutomationValue(this, out var value) && !string.IsNullOrEmpty(value)
		? value
		: Name;

	public string Content => Text;

	public string ControlType => GetControlTypeName(ReadCurrent(() => Element.Current.ControlType));

	public string LocalizedControlType => ReadCurrent(() => Element.Current.LocalizedControlType) ?? string.Empty;

	public bool IsEnabled => ReadCurrent(() => Element.Current.IsEnabled);

	public bool Enabled => IsEnabled;

	public bool IsVisible => !ReadCurrent(() => Element.Current.IsOffscreen);

	public bool Visible => IsVisible;

	public int X => GetBounds().X;

	public int Y => GetBounds().Y;

	public int Left => X;

	public int Top => Y;

	public int ActualWidth => GetBounds().Width;

	public int ActualHeight => GetBounds().Height;

	public int Width => ActualWidth;

	public int Height => ActualHeight;

	public string MappedTypeName => MapTypeName(ReadCurrent(() => Element.Current.ControlType), ClassName, LocalizedControlType);

	public static bool IsAutomationTargetId(string? targetId)
	{
		return targetId is not null
			&& !string.IsNullOrWhiteSpace(targetId)
			&& targetId.StartsWith("uia-0x", StringComparison.OrdinalIgnoreCase);
	}

	public static string CreateTargetId(IntPtr rootHandle, AutomationElement element)
	{
		return $"uia-0x{rootHandle.ToInt64():X16}-{CreateElementIdPart(element)}";
	}

	public static string MapTypeName(ControlType? controlType, string className, string localizedControlType)
	{
		if (controlType == System.Windows.Automation.ControlType.Button)
			return "Button";
		if (controlType == System.Windows.Automation.ControlType.Edit)
			return "TextBox";
		if (controlType == System.Windows.Automation.ControlType.ComboBox)
			return "ComboBox";
		if (controlType == System.Windows.Automation.ControlType.List)
			return "ListBox";
		if (controlType == System.Windows.Automation.ControlType.DataGrid || controlType == System.Windows.Automation.ControlType.Table)
			return "ListView";
		if (controlType == System.Windows.Automation.ControlType.Tree)
			return "TreeView";
		if (controlType == System.Windows.Automation.ControlType.Text)
			return "TextBlock";
		if (controlType == System.Windows.Automation.ControlType.Window)
			return "Dialog";

		if (!string.IsNullOrWhiteSpace(className))
			return className;

		if (!string.IsNullOrWhiteSpace(localizedControlType))
			return CultureInfo.InvariantCulture.TextInfo.ToTitleCase(localizedControlType);

		return "AutomationElement";
	}

	private static string GetControlTypeName(ControlType? controlType)
	{
		const string prefix = "ControlType.";
		var name = controlType?.ProgrammaticName ?? string.Empty;
		return name.StartsWith(prefix, StringComparison.Ordinal) ? name.Substring(prefix.Length) : name;
	}

	private static string CreateElementIdPart(AutomationElement element)
	{
		try
		{
			var runtimeId = element.GetRuntimeId();
			if (runtimeId is not null && runtimeId.Length != 0)
				return string.Join(".", runtimeId.Select(x => x.ToString("X8", CultureInfo.InvariantCulture)));
		}
		catch (ElementNotAvailableException)
		{
		}
		catch (InvalidOperationException)
		{
		}

		var fallback = string.Join("|", new[]
		{
			ReadCurrent(() => element.Current.AutomationId),
			ReadCurrent(() => element.Current.ControlType?.ProgrammaticName),
			ReadCurrent(() => element.Current.ClassName),
			ReadCurrent(() => element.Current.Name),
			ReadCurrent(() => element.Current.BoundingRectangle.ToString(CultureInfo.InvariantCulture)),
		});
		return $"fallback-{Math.Abs(fallback.GetHashCode()).ToString("X8", CultureInfo.InvariantCulture)}";
	}

	private Drawing.Rectangle GetBounds()
	{
		return NativeWindowService.TryGetBounds(this, out var bounds)
			? bounds
			: Drawing.Rectangle.Empty;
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
}
