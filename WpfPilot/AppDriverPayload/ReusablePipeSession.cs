namespace WpfPilot.AppDriverPayload;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using WpfPilot.AppDriverPayload.Commands;
using WpfPilot.AppDriverPayload.Streaming;
using WpfPilot.Contracts;
using WpfPilot.Interop;
using WpfPilot.Utility;

internal sealed class ReusablePipeSession
{
	public ReusablePipeSession(string pipeName)
		: this(pipeName, RunReusableCommandLoop)
	{
	}

	public ReusablePipeSession(string pipeName, Action<string> runCommandLoop)
		: this(pipeName, session => runCommandLoop(session.PipeName))
	{
	}

	private ReusablePipeSession(string pipeName, Action<ReusablePipeSession> runCommandLoop)
	{
		PipeName = pipeName ?? throw new ArgumentNullException(nameof(pipeName));
		RunCommandLoop = runCommandLoop ?? throw new ArgumentNullException(nameof(runCommandLoop));
	}

	public void Start()
	{
		if (Interlocked.Exchange(ref Started, 1) == 1)
			return;

		var thread = new Thread(() => RunCommandLoop(this))
		{
			IsBackground = true,
			Name = $"{nameof(ReusablePipeSession)}:{PipeName}",
		};
		thread.SetApartmentState(ApartmentState.STA);
		thread.Start();
	}

	public string PipeName { get; }
	public bool IsStarted => Started == 1;
	public bool IsBusy { get; private set; }
	public int TotalCommandsHandled { get; private set; }
	public IReadOnlyList<StreamSubscription> ActiveSubscriptions
	{
		get
		{
			lock (Subscriptions)
				return Subscriptions.Values.ToArray();
		}
	}

	public StreamSubscription StartSubscription(string kind)
	{
		return StartSubscription(kind, connectionId: null, tryWrite: null, intervalMs: 1_000, propertyNames: new string[0], format: "png", targetId: null);
	}

	public StreamSubscription StartSubscription(
		string kind,
		string? connectionId,
		Func<object, bool>? tryWrite,
		int intervalMs,
		IEnumerable<string> propertyNames,
		string format,
		string? targetId,
		bool startImmediately = true)
	{
		var subscriptionId = Guid.NewGuid().ToString("N");
		var subscription = CreateSubscription(subscriptionId, kind, connectionId, tryWrite, intervalMs, propertyNames, format, targetId);
		lock (Subscriptions)
			Subscriptions[subscription.SubscriptionId] = subscription;

		if (startImmediately)
			StartSubscription(subscription);

		return subscription;
	}

	public void StartSubscription(StreamSubscription subscription)
	{
		_ = subscription ?? throw new ArgumentNullException(nameof(subscription));
		subscription.Start();
		if (subscription.Completion is null)
			return;

		subscription.Completion.ContinueWith(_ =>
		{
			lock (Subscriptions)
				Subscriptions.Remove(subscription.SubscriptionId);
		});
	}

	public bool StopSubscription(string subscriptionId)
	{
		lock (Subscriptions)
		{
			if (!Subscriptions.TryGetValue(subscriptionId, out var subscription))
				return false;

			Subscriptions.Remove(subscriptionId);
			subscription.Stop();
			return true;
		}
	}

	public void StopSubscriptionsForConnection(string connectionId)
	{
		if (string.IsNullOrEmpty(connectionId))
			return;

		StreamSubscription[] subscriptions;
		lock (Subscriptions)
		{
			subscriptions = Subscriptions.Values
				.Where(x => string.Equals(x.ConnectionId, connectionId, StringComparison.Ordinal))
				.ToArray();

			foreach (var subscription in subscriptions)
				Subscriptions.Remove(subscription.SubscriptionId);
		}

		foreach (var subscription in subscriptions)
			subscription.Stop();
	}

	private Action<ReusablePipeSession> RunCommandLoop { get; }
	private Dictionary<string, StreamSubscription> Subscriptions { get; } = new Dictionary<string, StreamSubscription>();
	private int Started;

	private static StreamSubscription CreateSubscription(
		string subscriptionId,
		string kind,
		string? connectionId,
		Func<object, bool>? tryWrite,
		int intervalMs,
		IEnumerable<string> propertyNames,
		string format,
		string? targetId)
	{
		return kind switch
		{
			ProtocolConstants.StreamKinds.VisualTree => new VisualTreeStreamSubscription(subscriptionId, kind, connectionId, intervalMs, propertyNames, tryWrite),
			ProtocolConstants.StreamKinds.VisualTreeDelta => new VisualTreeStreamSubscription(subscriptionId, kind, connectionId, intervalMs, propertyNames, tryWrite),
			ProtocolConstants.StreamKinds.Screenshot => new ScreenshotStreamSubscription(subscriptionId, kind, connectionId, intervalMs, format, targetId, tryWrite),
			ProtocolConstants.StreamKinds.EventLog => new EventLogStreamSubscription(subscriptionId, kind, connectionId, intervalMs, tryWrite),
			_ => throw new InvalidOperationException($"Unsupported stream kind: {kind}"),
		};
	}

	private static void RunReusableCommandLoop(ReusablePipeSession session)
	{
		Log.Info($"Processing reusable CLI commands using pipe `{session.PipeName}`");

		using var channel = new ReusableNamedPipeServer(session.PipeName);
		channel.ClientDisconnected += session.StopSubscriptionsForConnection;
		while (true)
		{
			NamedPipeServer.Command? command = null;
			try
			{
				command = channel.WaitForNextCommand();
				if (!command.HasValue)
					continue;

				var commandKind = AppDriverPayload.GetCommandKind(command.Value);
				var reportsBusy = commandKind != ProtocolConstants.Commands.Hello && commandKind != ProtocolConstants.Commands.PipeStatus;
				if (reportsBusy)
					session.IsBusy = true;

				session.TotalCommandsHandled++;
				try
				{
					var result = AppDriverPayload.ProcessCommandWithUi(command.Value, session);
					if (result == ThreadUtility.UIThreadRunResult.Unable)
						return;
				}
				finally
				{
					if (reportsBusy)
						session.IsBusy = false;
				}
			}
			catch (Exception ex)
			{
				if (command.HasValue && !command.Value.CheckHasResponded())
					command.Value.Respond(StandardIpcResponse.FromError(ex.ToString()));

				Log.Info($"Reusable pipe listener recovered from client failure.\n{ex}");
			}
		}
	}
}
