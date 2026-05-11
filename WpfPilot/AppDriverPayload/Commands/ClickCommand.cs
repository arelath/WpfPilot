namespace WpfPilot.AppDriverPayload.Commands;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WpfPilot.AppDriverPayload;
using WpfPilot.Contracts;
using WpfPilot.Utility;
using WpfPilot.Utility.WindowsAPI;
using WpfPilot.Utility.WpfUtility;
using WpfPilot.Utility.WpfUtility.Helpers;
using WpfPilot.Utility.WpfUtility.SelectionHighlight;
using WpfPilot.Utility.WpfUtility.Tree;
using static WpfPilot.Interop.NamedPipeServer;
using WinForms = System.Windows.Forms;

internal static class ClickCommand
{
	public static void Process(ClickCommandRequest request, Command command, TreeItem appRoot)
	{
		var targetIdString = request.TargetId;
		if (string.IsNullOrWhiteSpace(targetIdString))
			throw new ArgumentException($"Invalid TargetId `{targetIdString}`");

		var target = TreeItem.GetTarget(appRoot, targetIdString);
		if (target is null)
		{
			command.Respond(StandardIpcResponse.StaleElement());
			return;
		}

		var mouseButtonString = request.MouseButton;
		if (mouseButtonString != "Right" && mouseButtonString != "Left")
			throw new ArgumentException($"Invalid MouseButton `{mouseButtonString}`. Expected `Left` or `Right`.");

		if (target is NativeWindow nativeWindow)
		{
			NativeWindowService.Click(nativeWindow, mouseButtonString);
			command.Respond(StandardIpcResponse.Succeeded());
			return;
		}

		if (target is NativeAutomationElement nativeAutomationElement)
		{
			command.Respond(StandardIpcResponse.Succeeded(NativeWindowService.Click(nativeAutomationElement, mouseButtonString)));
			return;
		}

		if (target is WinForms.Control winFormsControl)
		{
			ClickWinFormsControl(winFormsControl, mouseButtonString);
			command.Respond(StandardIpcResponse.Succeeded());
			return;
		}

		var targetUIElement = target as UIElement;

		// No-op seems better than an exception in this case. Possibly review this.
		if (targetUIElement is null)
			return;

		UIHighlight.Select(targetUIElement);
		using var reset = new ScopeGuard(exitAction: AppHooks.ResetMouseState);

		var mouseButton = (MouseButton) Enum.Parse(typeof(MouseButton), mouseButtonString);
		var targets = GetAscendingVisualTree(targetUIElement);

		/**
		 * Do mouse down events.
		 */
		AppHooks.SetButton(mouseButton, isPressed: true);
		DoClick(UIElement.PreviewMouseDownEvent, targetUIElement, mouseButton, targets);
		DoClick(UIElement.MouseDownEvent, targetUIElement, mouseButton, targets);

		/**
		 * Do mouse up events.
		 */
		AppHooks.SetButton(mouseButton, isPressed: false);
		DoClick(UIElement.PreviewMouseUpEvent, targetUIElement, mouseButton, targets);
		DoClick(UIElement.MouseUpEvent, targetUIElement, mouseButton, targets);

		// Open ContextMenu if applicable.
		if (mouseButton == MouseButton.Right && targetUIElement is DependencyObject dp)
		{
			if (dp.GetValue(ContextMenuService.ContextMenuProperty) is ContextMenu cm)
			{
				cm.PlacementTarget = targetUIElement;
				cm.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
				cm.IsOpen = true;
			}
		}

		command.Respond(StandardIpcResponse.Succeeded());
	}

	private static void ClickWinFormsControl(WinForms.Control control, string mouseButtonString)
	{
		control.Focus();

		if (mouseButtonString == "Left" && TryPerformWinFormsClick(control))
			return;

		SendWinFormsMouseClick(control, mouseButtonString);
	}

	private static bool TryPerformWinFormsClick(WinForms.Control control)
	{
		var performClick = control.GetType().GetMethod("PerformClick", BindingFlags.Instance | BindingFlags.Public);
		if (performClick is not null && control.CanSelect)
		{
			performClick.Invoke(control, null);
			return true;
		}

		var onClick = control.GetType().GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic);
		if (onClick is not null && !control.CanSelect)
		{
			onClick.Invoke(control, new object[] { EventArgs.Empty });
			return true;
		}

		return false;
	}

	private static void SendWinFormsMouseClick(WinForms.Control control, string mouseButtonString)
	{
		const uint wmLeftButtonDown = 0x0201;
		const uint wmLeftButtonUp = 0x0202;
		const uint wmRightButtonDown = 0x0204;
		const uint wmRightButtonUp = 0x0205;
		const int mkLeftButton = 0x0001;
		const int mkRightButton = 0x0002;

		var downMessage = mouseButtonString == "Left" ? wmLeftButtonDown : wmRightButtonDown;
		var upMessage = mouseButtonString == "Left" ? wmLeftButtonUp : wmRightButtonUp;
		var buttonFlag = mouseButtonString == "Left" ? mkLeftButton : mkRightButton;
		var x = Math.Max(0, control.Width / 2);
		var y = Math.Max(0, control.Height / 2);
		var coordinates = new IntPtr((y << 16) | (x & 0xFFFF));

		var handle = control.Handle;
		User32.SendMessage(handle, downMessage, new IntPtr(buttonFlag), coordinates);
		User32.SendMessage(handle, upMessage, IntPtr.Zero, coordinates);
	}

	private static void DoClick(RoutedEvent routedEvent, UIElement source, MouseButton mouseButton, IReadOnlyList<UIElement> targets)
	{
		var args = new object[]
		{
			new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, mouseButton)
			{
				RoutedEvent = routedEvent,
				Source = source,
			}
		};
		var methods = ReflectionUtility.GetCandidateMethods(typeof(UIElement), "RaiseTrustedEvent", InvokeCommandBindings, args);
		var raiseTrustedEvent = ReflectionUtility.FindAndInvokeBestMatch;

		AppHooks.MouseOverElement.SetValue(Mouse.PrimaryDevice, source);
		foreach (var target in targets)
			AppHooks.WriteElementOverElement.Invoke(target, new object[] { AppHooks.CoreFlags.IsMouseOverCache, true });

		raiseTrustedEvent(methods, source, args);
	}

	private static IReadOnlyList<UIElement> GetAscendingVisualTree(DependencyObject element)
	{
		var targets = new List<DependencyObject>();
		while (element is not null)
		{
			targets.Add(element);
			element = VisualTreeHelper.GetParent(element) ?? LogicalTreeHelper.GetParent(element);
		}

		return targets.OfType<UIElement>().ToList();
	}

	public const BindingFlags InvokeCommandBindings = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.FlattenHierarchy;
}
