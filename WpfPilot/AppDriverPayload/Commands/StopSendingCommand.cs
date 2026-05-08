namespace WpfPilot.AppDriverPayload.Commands;

using System;
using static WpfPilot.Interop.NamedPipeServer;

internal static class StopSendingCommand
{
	public static void Process(Command command, ReusablePipeSession? session)
	{
		if (session is null)
			throw new InvalidOperationException("StopSendingCommand requires a reusable session.");

		var subscriptionId = CommandValueReader.GetRequiredString(command.Value, "SubscriptionId");
		var stopped = session.StopSubscription(subscriptionId);
		command.Respond(new
		{
			SubscriptionId = subscriptionId,
			Status = stopped ? "stopped" : "unknown-subscription",
		});
	}
}
