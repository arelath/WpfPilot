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

			if (target is NativeWindow nativeWindow)
			{
				TypeNativeWindow(nativeWindow, text, request.ClearFirst);
				command.Respond(StandardIpcResponse.Succeeded());
				return;
			}

			if (target is NativeAutomationElement nativeAutomationElement)
			{
				TypeNativeAutomationElement(nativeAutomationElement, text, request.ClearFirst);
				command.Respond(StandardIpcResponse.Succeeded());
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

	private static void TypeNativeWindow(NativeWindow window, string text, bool clearFirst)
	{
		NativeWindowService.Focus(window);
		var nextText = clearFirst ? text : window.Text + text;
		NativeWindowService.TrySetText(window, nextText);
	}

	private static void TypeNativeAutomationElement(NativeAutomationElement element, string text, bool clearFirst)
	{
		NativeWindowService.Focus(element);
		var nextText = clearFirst ? text : element.Text + text;
		NativeWindowService.TrySetText(element, nextText);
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
