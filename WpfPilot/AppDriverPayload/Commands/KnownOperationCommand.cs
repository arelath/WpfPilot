namespace WpfPilot.AppDriverPayload.Commands;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows;
using WpfPilot.Contracts;
using WpfPilot.Utility.WpfUtility;
using WpfPilot.Utility.WpfUtility.Tree;
using static WpfPilot.Interop.NamedPipeServer;
using WinForms = System.Windows.Forms;

internal static class KnownOperationCommand
{
	public static void Process(KnownOperationCommandRequest request, Command command, TreeItem appRoot)
	{
		var target = FocusCommand.ResolveTarget(request.TargetId, appRoot);
		if (target is null)
		{
			command.Respond(StandardIpcResponse.StaleElement());
			return;
		}

		var operation = request.Operation;
		switch (operation)
		{
			case "Focus":
				command.Respond(StandardIpcResponse.Succeeded(Focus(target)));
				return;
			case "AcceptDialog":
				command.Respond(StandardIpcResponse.Succeeded(AcceptDialog(target)));
				return;
			case "CancelDialog":
				command.Respond(StandardIpcResponse.Succeeded(CancelDialog(target)));
				return;
			case "BringIntoView":
				if (target is WinForms.Control winFormsControl)
				{
					ScrollIntoView(winFormsControl);
					command.Respond(StandardIpcResponse.Succeeded());
					return;
				}

				InvokeNoArg(target, "BringIntoView");
				command.Respond(StandardIpcResponse.Succeeded());
				return;
			case "Select":
				if (target is WinForms.Control selectableControl)
				{
					selectableControl.Select();
					command.Respond(StandardIpcResponse.Succeeded());
					return;
				}

				SetBooleanPropertyOrInvoke(target, new[] { "IsSelected" }, true, operation);
				command.Respond(StandardIpcResponse.Succeeded());
				return;
			case "Expand":
				SetBooleanPropertyOrInvoke(target, new[] { "IsExpanded" }, true, operation);
				command.Respond(StandardIpcResponse.Succeeded());
				return;
			case "Collapse":
				SetBooleanPropertyOrInvoke(target, new[] { "IsExpanded" }, false, operation);
				command.Respond(StandardIpcResponse.Succeeded());
				return;
			case "Check":
				SetBooleanPropertyOrInvoke(target, new[] { "IsChecked", "Checked" }, true, operation);
				command.Respond(StandardIpcResponse.Succeeded());
				return;
			case "Uncheck":
				SetBooleanPropertyOrInvoke(target, new[] { "IsChecked", "Checked" }, false, operation);
				command.Respond(StandardIpcResponse.Succeeded());
				return;
			default:
				throw new InvalidOperationException($"Operation `{operation}` is not allow-listed.");
		}
	}

	private static bool Focus(object target)
	{
		return target switch
		{
			NativeWindow nativeWindow => NativeWindowService.Focus(nativeWindow),
			NativeAutomationElement nativeAutomationElement => NativeWindowService.Focus(nativeAutomationElement),
			UIElement uiElement => uiElement.Focus(),
			WinForms.Control winFormsControl => winFormsControl.Focus(),
			_ => false,
		};
	}

	private static bool AcceptDialog(object target)
	{
		return target switch
		{
			NativeWindow nativeWindow => NativeWindowService.AcceptDialog(nativeWindow),
			NativeAutomationElement nativeAutomationElement => NativeWindowService.Click(nativeAutomationElement, "Left"),
			_ => throw new InvalidOperationException("AcceptDialog is only supported on native dialog targets."),
		};
	}

	private static bool CancelDialog(object target)
	{
		return target switch
		{
			NativeWindow nativeWindow => NativeWindowService.CancelDialog(nativeWindow),
			NativeAutomationElement nativeAutomationElement => NativeWindowService.Click(nativeAutomationElement, "Left"),
			_ => throw new InvalidOperationException("CancelDialog is only supported on native dialog targets."),
		};
	}

	private static void ScrollIntoView(WinForms.Control control)
	{
		if (control.Parent is WinForms.ScrollableControl scrollableControl)
			scrollableControl.ScrollControlIntoView(control);
	}

	private static void SetBooleanPropertyOrInvoke(object target, IReadOnlyList<string> propertyNames, bool value, string methodName)
	{
		foreach (var propertyName in propertyNames)
		{
			var property = target.GetType().GetProperty(propertyName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
			if (property?.CanWrite == true && (property.PropertyType == typeof(bool) || property.PropertyType == typeof(bool?)))
			{
				property.SetValue(target, value);
				return;
			}
		}

		InvokeNoArg(target, methodName);
	}

	private static void InvokeNoArg(object target, string methodName)
	{
		var method = target.GetType()
			.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
			.FirstOrDefault(x => x.Name == methodName && x.GetParameters().Length == 0);
		if (method is null)
			throw new InvalidOperationException($"Cannot find no-argument operation `{methodName}` on `{target.GetType()}`.");

		method.Invoke(target, null);
	}
}
