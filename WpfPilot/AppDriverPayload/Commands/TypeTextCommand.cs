namespace WpfPilot.AppDriverPayload.Commands;

using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using WpfPilot.Contracts;
using WpfPilot.Utility.WpfUtility;
using WpfPilot.Utility.WpfUtility.Tree;
using static WpfPilot.Interop.NamedPipeServer;
using WinForms = System.Windows.Forms;

internal static class TypeTextCommand
{
	public static void Process(TypeTextCommandRequest request, Command command, TreeItem appRoot)
	{
		var text = request.Text;
		var targetId = request.TargetId;
		if (!string.IsNullOrWhiteSpace(targetId))
		{
			var target = FocusCommand.ResolveTarget(targetId, appRoot);
			if (target is null)
			{
				command.Respond(StandardIpcResponse.StaleElement());
				return;
			}

			if (target is WinForms.Control winFormsControl)
			{
				TypeWinFormsControl(winFormsControl, text, request.ClearFirst);
				command.Respond(StandardIpcResponse.Succeeded());
				return;
			}

			if (target is UIElement uiElement)
			{
				uiElement.Focus();

				if (request.ClearFirst)
					ClearText(target);

				KeyboardInput.Type(text);
				command.Respond(StandardIpcResponse.Succeeded());
				return;
			}
		}

		new WpfPilot.Keyboard(() => { }).Type(text);
		command.Respond(StandardIpcResponse.Succeeded());
	}

	private static void TypeWinFormsControl(WinForms.Control control, string text, bool clearFirst)
	{
		control.Focus();

		if (control is WinForms.TextBoxBase textBox)
		{
			if (clearFirst)
				textBox.Clear();

			textBox.SelectedText = text;
			return;
		}

		if (clearFirst)
			control.Text = string.Empty;

		control.Text += text;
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
