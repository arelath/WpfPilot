namespace WpfPilot.AppDriverPayload.Commands;

using System;
using System.Reflection;
using System.Windows;
using WpfPilot.Utility.WpfUtility;
using WpfPilot.Utility.WpfUtility.Tree;
using static WpfPilot.Interop.NamedPipeServer;

internal static class KnownOperationCommand
{
	public static void Process(Command command, TreeItem appRoot)
	{
		var target = FocusCommand.ResolveTarget(command, appRoot);
		if (target is null)
		{
			command.Respond(new { Value = "StaleElement" });
			return;
		}

		var operation = PropInfo.GetPropertyValue(command.Value, "Operation")?.ToString() ?? throw new ArgumentNullException("Missing Operation property.");
		switch (operation)
		{
			case "Focus":
				command.Respond(new { Success = target is UIElement uiElement && uiElement.Focus() });
				return;
			case "BringIntoView":
				InvokeNoArg(target, "BringIntoView");
				command.Respond(new { Success = true });
				return;
			case "Select":
			case "Expand":
			case "Collapse":
			case "Check":
			case "Uncheck":
				InvokeNoArg(target, operation);
				command.Respond(new { Success = true });
				return;
			default:
				throw new InvalidOperationException($"Operation `{operation}` is not allow-listed.");
		}
	}

	private static void InvokeNoArg(object target, string methodName)
	{
		var method = target.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
		if (method is null || method.GetParameters().Length != 0)
			throw new InvalidOperationException($"Cannot find no-argument operation `{methodName}` on `{target.GetType()}`.");

		method.Invoke(target, null);
	}
}
