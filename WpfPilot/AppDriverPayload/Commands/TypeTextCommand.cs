namespace WpfPilot.AppDriverPayload.Commands;

using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using WpfPilot.Contracts;
using WpfPilot.Utility.WpfUtility;
using WpfPilot.Utility.WpfUtility.Tree;
using static WpfPilot.Interop.NamedPipeServer;

internal static class TypeTextCommand
{
	public static void Process(Command command, TreeItem appRoot)
	{
		var request = CommandValueReader.Read<TypeTextCommandRequest>(command.Value);
		var text = request.Text;
		var targetId = request.TargetId;
		if (!string.IsNullOrWhiteSpace(targetId))
		{
			var target = FocusCommand.ResolveTarget(command, appRoot);
			if (target is null)
			{
				command.Respond(StandardIpcResponse.StaleElement());
				return;
			}

			if (target is UIElement uiElement)
				uiElement.Focus();

			if (request.ClearFirst)
				ClearText(target);
		}

		new WpfPilot.Keyboard(() => { }).Type(text);
		command.Respond(StandardIpcResponse.Succeeded());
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
