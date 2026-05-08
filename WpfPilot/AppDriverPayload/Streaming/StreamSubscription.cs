namespace WpfPilot.AppDriverPayload.Streaming;

internal sealed class StreamSubscription
{
	public StreamSubscription(string subscriptionId, string kind)
	{
		SubscriptionId = subscriptionId;
		Kind = kind;
	}

	public string SubscriptionId { get; }
	public string Kind { get; }
}
