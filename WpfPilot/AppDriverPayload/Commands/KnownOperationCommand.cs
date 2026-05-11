namespace WpfPilot.AppDriverPayload.Commands;

using System;
using System.Linq;
using System.Reflection;
using System.Windows;
using WpfPilot.Contracts;
using WpfPilot.Utility.WpfUtility;
using WpfPilot.Utility.WpfUtility.Tree;
using static WpfPilot.Interop.NamedPipeServer;

internal static class KnownOperationCommand
{
	public static void Process(Command command, TreeItem appRoot)
	{
		var request = CommandValueReader.Read<KnownOperationCommandRequest>(command.Value);
		var target = FocusCommand.ResolveTarget(command, appRoot);
		if (target is null)
		{
			command.Respond(StandardIpcResponse.StaleElement());
			return;
		}

		var operation = request.Operation;
		switch (operation)
		{
			case "Focus":
				command.Respond(StandardIpcResponse.Succeeded(target is UIElement uiElement && uiElement.Focus()));
				return;
			case "BringIntoView":
				InvokeNoArg(target, "BringIntoView");
				command.Respond(StandardIpcResponse.Succeeded());
				return;
			case "Select":
				SetBooleanPropertyOrInvoke(target, "IsSelected", true, operation);
				command.Respond(StandardIpcResponse.Succeeded());
				return;
			case "Expand":
				SetBooleanPropertyOrInvoke(target, "IsExpanded", true, operation);
				command.Respond(StandardIpcResponse.Succeeded());
				return;
			case "Collapse":
				SetBooleanPropertyOrInvoke(target, "IsExpanded", false, operation);
				command.Respond(StandardIpcResponse.Succeeded());
				return;
			case "Check":
				SetBooleanPropertyOrInvoke(target, "IsChecked", true, operation);
				command.Respond(StandardIpcResponse.Succeeded());
				return;
			case "Uncheck":
				SetBooleanPropertyOrInvoke(target, "IsChecked", false, operation);
				command.Respond(StandardIpcResponse.Succeeded());
				return;
			default:
				throw new InvalidOperationException($"Operation `{operation}` is not allow-listed.");
		}
	}

	private static void SetBooleanPropertyOrInvoke(object target, string propertyName, bool value, string methodName)
	{
		var property = target.GetType().GetProperty(propertyName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
		if (property?.CanWrite == true && (property.PropertyType == typeof(bool) || property.PropertyType == typeof(bool?)))
		{
			property.SetValue(target, value);
			return;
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
