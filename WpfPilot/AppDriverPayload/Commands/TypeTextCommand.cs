namespace WpfPilot.AppDriverPayload.Commands;

using System;
using System.Windows;
using WpfPilot.Utility.WpfUtility;
using WpfPilot.Utility.WpfUtility.Tree;
using static WpfPilot.Interop.NamedPipeServer;

internal static class TypeTextCommand
{
	public static void Process(Command command, TreeItem appRoot)
	{
		var text = PropInfo.GetPropertyValue(command.Value, "Text")?.ToString() ?? throw new ArgumentNullException("Missing Text property.");
		var targetId = PropInfo.GetPropertyValue(command.Value, "TargetId")?.ToString();
		if (!string.IsNullOrWhiteSpace(targetId))
		{
			var target = FocusCommand.ResolveTarget(command, appRoot);
			if (target is null)
			{
				command.Respond(new { Value = "StaleElement" });
				return;
			}

			if (target is UIElement uiElement)
				uiElement.Focus();
		}

		new WpfPilot.Keyboard(() => { }).Type(text);
		command.Respond(new { Success = true });
	}
}
