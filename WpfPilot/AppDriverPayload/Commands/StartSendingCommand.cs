namespace WpfPilot.AppDriverPayload.Commands;

using System;
using WpfPilot.Contracts;
using static WpfPilot.Interop.NamedPipeServer;

internal static class StartSendingCommand
{
	public static void Process(Command command, ReusablePipeSession? session)
	{
		if (session is null)
			throw new InvalidOperationException("StartSendingCommand requires a reusable session.");

		var request = CommandValueReader.Read<StartSendingCommandRequest>(command.Value);
		var streamKind = request.StreamKind;
		command.HoldConnectionOpen?.Invoke();

		var subscription = session.StartSubscription(
			streamKind,
			command.ConnectionId,
			command.TrySend is null ? (Func<object, bool>?) null : value => command.TrySend(value),
			request.IntervalMs,
			request.PropNames ?? new string[0],
			request.Format,
			request.TargetId,
			startImmediately: false);

		command.Respond(new StartSendingCommandResponse(
			subscription.SubscriptionId,
			subscription.Kind,
			ProtocolConstants.Statuses.Started));

		session.StartSubscription(subscription);
	}
}
