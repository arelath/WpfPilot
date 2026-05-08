namespace WpfPilot.AppDriverPayload.Commands;

using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using WpfPilot.Utility.WpfUtility;
using WpfPilot.Utility.WpfUtility.Tree;
using static WpfPilot.Interop.NamedPipeServer;

internal static class TypeTextCommand
{
	public static void Process(Command command, TreeItem appRoot)
	{
		var text = CommandValueReader.GetRequiredString(command.Value, "Text");
		var targetId = CommandValueReader.GetOptionalString(command.Value, "TargetId");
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

			if (CommandValueReader.GetBoolean(command.Value, "ClearFirst"))
				ClearText(target);
		}

		new WpfPilot.Keyboard(() => { }).Type(text);
		command.Respond(new { Success = true });
	}

	private static void ClearText(object target)
	{
		if (target is TextBox textBox)
		{
			textBox.Clear();
			return;
		}

		if (target is TextBoxBase textBoxBase)
			textBoxBase.SelectAll();
	}
}
