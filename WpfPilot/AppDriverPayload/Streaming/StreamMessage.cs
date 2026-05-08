namespace WpfPilot.AppDriverPayload.Streaming;

internal sealed class StreamMessage
{
	public StreamMessage(string subscriptionId, string kind, object? data)
	{
		SubscriptionId = subscriptionId;
		Kind = kind;
		Data = data;
	}

	public string SubscriptionId { get; }
	public string Kind { get; }
	public object? Data { get; }
}
