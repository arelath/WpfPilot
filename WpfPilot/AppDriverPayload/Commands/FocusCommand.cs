namespace WpfPilot.AppDriverPayload.Commands;

using System;
using System.Windows;
using WpfPilot.Utility.WpfUtility;
using WpfPilot.Utility.WpfUtility.Tree;
using static WpfPilot.Interop.NamedPipeServer;

internal static class FocusCommand
{
	public static void Process(Command command, TreeItem appRoot)
	{
		var target = ResolveTarget(command, appRoot);
		if (target is null)
		{
			command.Respond(new { Value = "StaleElement" });
			return;
		}

		if (target is not UIElement uiElement)
			throw new InvalidOperationException("Focus is only supported on UIElement targets.");

		command.Respond(new { Success = uiElement.Focus() });
	}

	internal static object? ResolveTarget(Command command, TreeItem appRoot)
	{
		var targetIdString = PropInfo.GetPropertyValue(command.Value, "TargetId") ?? throw new ArgumentNullException("Missing TargetId property.");
		if (!Guid.TryParse(targetIdString, out Guid targetId))
			throw new ArgumentException($"Invalid TargetId `{targetIdString}`");

		return TreeItem.GetTarget(appRoot, targetId);
	}
}
