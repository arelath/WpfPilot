namespace WpfPilot.AppDriverPayload.Commands;

using System.Linq;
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
			IsSending = session?.ActiveSubscriptions.Count > 0,
			ActiveSubscriptions = session?.ActiveSubscriptions.Select(x => new { x.SubscriptionId, x.Kind, x.ConnectionId, x.MessageCount }).ToArray() ?? new object[0],
			TotalCommandsHandled = session?.TotalCommandsHandled ?? 0,
			IdleMode = "waiting-for-client-or-command",
		});
	}
}
