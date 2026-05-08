namespace WpfPilot.AppDriverPayload.Streaming;

using System;

internal sealed class StreamMessage
{
	public StreamMessage(string subscriptionId, string kind, long sequence, DateTimeOffset timestampUtc, object? data)
	{
		SubscriptionId = subscriptionId;
		Kind = kind;
		Sequence = sequence;
		TimestampUtc = timestampUtc;
		Data = data;
	}

	public string SubscriptionId { get; }
	public string Kind { get; }
	public long Sequence { get; }
	public DateTimeOffset TimestampUtc { get; }
	public object? Data { get; }
}
