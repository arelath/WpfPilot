namespace WpfPilot.AppDriverPayload.Streaming;

using System;
using System.Threading;

internal sealed class EventLogStreamSubscription : StreamSubscription
{
	public EventLogStreamSubscription(
		string subscriptionId,
		string kind,
		string? connectionId,
		int intervalMs,
		Func<object, bool>? tryWrite)
		: base(subscriptionId, kind, connectionId, intervalMs, tryWrite)
	{
	}

	protected override object? Produce(CancellationToken token)
	{
		return new
		{
			EventKind = "heartbeat",
			TimestampUtc = DateTimeOffset.UtcNow,
		};
	}
}
