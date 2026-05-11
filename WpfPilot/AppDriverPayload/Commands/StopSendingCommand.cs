namespace WpfPilot.AppDriverPayload.Commands;

using System;
using WpfPilot.Contracts;
using static WpfPilot.Interop.NamedPipeServer;

internal static class StopSendingCommand
{
	public static void Process(Command command, ReusablePipeSession? session)
	{
		if (session is null)
			throw new InvalidOperationException("StopSendingCommand requires a reusable session.");

		var subscriptionId = CommandValueReader.Read<StopSendingCommandRequest>(command.Value).SubscriptionId;
		var stopped = session.StopSubscription(subscriptionId);
		command.Respond(new StopSendingCommandResponse(
			subscriptionId,
			stopped ? ProtocolConstants.Statuses.Stopped : ProtocolConstants.Statuses.UnknownSubscription));
	}
}
