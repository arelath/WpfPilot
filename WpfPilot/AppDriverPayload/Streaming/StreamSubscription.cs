namespace WpfPilot.AppDriverPayload.Streaming;

using System;
using System.Threading;
using System.Threading.Tasks;
using WpfPilot.Utility;

internal abstract class StreamSubscription : IDisposable
{
	protected StreamSubscription(
		string subscriptionId,
		string kind,
		string? connectionId,
		int intervalMs,
		Func<object, bool>? tryWrite)
	{
		SubscriptionId = subscriptionId ?? throw new ArgumentNullException(nameof(subscriptionId));
		Kind = kind ?? throw new ArgumentNullException(nameof(kind));
		ConnectionId = connectionId;
		IntervalMs = Math.Max(50, intervalMs);
		TryWrite = tryWrite;
	}

	public void Start()
	{
		if (TryWrite is null || Completion is not null)
			return;

		Completion = Task.Run(() => Run(Cancellation.Token));
	}

	public void Stop()
	{
		Cancellation.Cancel();
	}

	public void Dispose()
	{
		Stop();
		Cancellation.Dispose();
	}

	public string SubscriptionId { get; }
	public string Kind { get; }
	public string? ConnectionId { get; }
	public Task? Completion { get; private set; }
	public int MessageCount => Sequence;
	public bool IsCancellationRequested => Cancellation.IsCancellationRequested;

	protected abstract object? Produce(CancellationToken token);

	private void Run(CancellationToken token)
	{
		try
		{
			Task.Delay(IntervalMs, token).GetAwaiter().GetResult();
		}
		catch (TaskCanceledException)
		{
			return;
		}
		catch (OperationCanceledException)
		{
			return;
		}

		while (!token.IsCancellationRequested)
		{
			try
			{
				var data = Produce(token);
				if (token.IsCancellationRequested)
					return;

				var message = new StreamMessage(SubscriptionId, Kind, Interlocked.Increment(ref Sequence), DateTimeOffset.UtcNow, data);
				if (!TryWrite!(message))
				{
					Log.Info($"Stream subscription `{SubscriptionId}` stopped because the client writer was unavailable.");
					return;
				}

				Task.Delay(IntervalMs, token).GetAwaiter().GetResult();
			}
			catch (TaskCanceledException)
			{
				return;
			}
			catch (OperationCanceledException)
			{
				return;
			}
			catch (Exception ex)
			{
				Log.Info($"Stream subscription `{SubscriptionId}` stopped after an error.\n{ex}");
				return;
			}
		}
	}

	private CancellationTokenSource Cancellation { get; } = new CancellationTokenSource();
	private Func<object, bool>? TryWrite { get; }
	private int IntervalMs { get; }
	private int Sequence;
}
