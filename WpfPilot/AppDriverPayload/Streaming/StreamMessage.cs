namespace WpfPilot.AppDriverPayload.Streaming;

internal sealed class StreamMessage
{
	public StreamMessage(string subscriptionId, string kind, long sequence, object? data)
	{
		SubscriptionId = subscriptionId;
		Kind = kind;
		Sequence = sequence;
		Data = data;
	}

	public string SubscriptionId { get; }
	public string Kind { get; }
	public long Sequence { get; }
	public object? Data { get; }
}
