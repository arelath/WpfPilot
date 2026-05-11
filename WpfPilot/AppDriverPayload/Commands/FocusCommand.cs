namespace WpfPilot.AppDriverPayload.Commands;

using System;
using System.Windows;
using WpfPilot.Contracts;
using WpfPilot.Utility.WpfUtility;
using WpfPilot.Utility.WpfUtility.Tree;
using static WpfPilot.Interop.NamedPipeServer;
using WinForms = System.Windows.Forms;

internal static class FocusCommand
{
	public static void Process(FocusCommandRequest request, Command command, TreeItem appRoot)
	{
		var target = ResolveTarget(request.TargetId, appRoot);
		if (target is null)
		{
			command.Respond(StandardIpcResponse.StaleElement());
			return;
		}

		if (target is NativeWindow nativeWindow)
		{
			command.Respond(StandardIpcResponse.Succeeded(NativeWindowService.Focus(nativeWindow)));
			return;
		}

		if (target is NativeAutomationElement nativeAutomationElement)
		{
			command.Respond(StandardIpcResponse.Succeeded(NativeWindowService.Focus(nativeAutomationElement)));
			return;
		}

		if (target is WinForms.Control winFormsControl)
		{
			command.Respond(StandardIpcResponse.Succeeded(winFormsControl.Focus()));
			return;
		}

		if (target is not UIElement uiElement)
			throw new InvalidOperationException("Focus is only supported on UIElement or WinForms Control targets.");

		command.Respond(StandardIpcResponse.Succeeded(uiElement.Focus()));
	}

	internal static object? ResolveTarget(string targetIdString, TreeItem appRoot)
	{
		if (string.IsNullOrWhiteSpace(targetIdString))
			throw new ArgumentException($"Invalid TargetId `{targetIdString}`");

		return TreeItem.GetTarget(appRoot, targetIdString);
	}
}
