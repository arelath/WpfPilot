namespace WpfPilot.AppDriverPayload.Commands;

using System.Linq;
using WpfPilot.Contracts;
using static WpfPilot.Interop.NamedPipeServer;

internal static class PipeStatusCommand
{
	public static void Process(PipeStatusCommandRequest request, Command command, string pipeName, ReusablePipeSession? session)
	{
		command.Respond(new PipeStatusCommandResponse(
			pipeName,
			session is not null,
			session?.IsBusy ?? false,
			session?.ActiveSubscriptions.Count > 0,
			session?.ActiveSubscriptions
				.Select(x => new ActiveSubscriptionResponse(x.SubscriptionId, x.Kind, x.ConnectionId, x.MessageCount))
				.ToArray() ?? new ActiveSubscriptionResponse[0],
			session?.TotalCommandsHandled ?? 0,
			"waiting-for-client-or-command"));
	}
}
