namespace WpfPilot.AppDriverPayload.Commands;

using System;
using static WpfPilot.Interop.NamedPipeServer;

internal static class StartSendingCommand
{
	public static void Process(Command command, ReusablePipeSession? session)
	{
		if (session is null)
			throw new InvalidOperationException("StartSendingCommand requires a reusable session.");

		var streamKind = CommandValueReader.GetRequiredString(command.Value, "StreamKind");
		command.HoldConnectionOpen?.Invoke();

		var subscription = session.StartSubscription(
			streamKind,
			command.ConnectionId,
			command.TrySend is null ? (Func<object, bool>?) null : value => command.TrySend(value),
			CommandValueReader.GetInt32(command.Value, "IntervalMs") ?? 1_000,
			CommandValueReader.GetStringValues(command.Value, "PropNames"),
			CommandValueReader.GetOptionalString(command.Value, "Format") ?? "png",
			CommandValueReader.GetOptionalString(command.Value, "TargetId"),
			startImmediately: false);

		command.Respond(new
		{
			SubscriptionId = subscription.SubscriptionId,
			StreamKind = subscription.Kind,
			Status = "started",
		});

		session.StartSubscription(subscription);
	}
}
