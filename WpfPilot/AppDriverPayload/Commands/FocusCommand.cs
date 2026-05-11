namespace WpfPilot.AppDriverPayload.Commands;

using System;
using System.Windows;
using WpfPilot.Contracts;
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
			command.Respond(StandardIpcResponse.StaleElement());
			return;
		}

		if (target is not UIElement uiElement)
			throw new InvalidOperationException("Focus is only supported on UIElement targets.");

		command.Respond(StandardIpcResponse.Succeeded(uiElement.Focus()));
	}

	internal static object? ResolveTarget(Command command, TreeItem appRoot)
	{
		var targetIdString = CommandValueReader.Read<FocusCommandRequest>(command.Value).TargetId;
		if (!Guid.TryParse(targetIdString, out Guid targetId))
			throw new ArgumentException($"Invalid TargetId `{targetIdString}`");

		return TreeItem.GetTarget(appRoot, targetId);
	}
}
