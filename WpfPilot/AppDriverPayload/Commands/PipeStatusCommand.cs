namespace WpfPilot.AppDriverPayload.Commands;

using System;
using static WpfPilot.Interop.NamedPipeServer;

internal static class PipeStatusCommand
{
	public static void Process(Command command, string pipeName, ReusablePipeSession? session)
	{
		command.Respond(new
		{
			PipeName = pipeName,
			IsReusable = session is not null,
			IsBusy = session?.IsBusy ?? false,
			IsSending = false,
			ActiveSubscriptions = new string[0],
			TotalCommandsHandled = session?.TotalCommandsHandled ?? 0,
			IdleMode = "waiting-for-client-or-command",
		});
	}
}
