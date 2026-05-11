namespace WpfPilot.Tests;

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using WpfPilot.AppDriverPayload;
using WpfPilot.AppDriverPayload.Commands;
using WpfPilot.AppDriverPayload.Streaming;
using WpfPilot.Contracts;
using WpfPilot.Interop;

[TestFixture]
public sealed class StreamingCommandTests
{
	[Test]
	public void StartStopSendingCommandsMaintainSessionSubscriptions()
	{
		var session = new ReusablePipeSession("pipe-name", _ => { });
		object? startResponse = null;
		object? stopResponse = null;
		var startRequest = new StartSendingCommandRequest("visual-tree");

		StartSendingCommand.Process(startRequest, CreateCommand(startRequest, response => startResponse = response), session);

		Assert.AreEqual(1, session.ActiveSubscriptions.Count);
		dynamic started = startResponse!;
		Assert.AreEqual("started", started.Status.ToString());
		Assert.AreEqual("visual-tree", started.StreamKind.ToString());
		var stopRequest = new StopSendingCommandRequest(started.SubscriptionId.ToString());

		StopSendingCommand.Process(stopRequest, CreateCommand(stopRequest, response => stopResponse = response), session);

		Assert.AreEqual(0, session.ActiveSubscriptions.Count);
		dynamic stopped = stopResponse!;
		Assert.AreEqual("stopped", stopped.Status.ToString());
	}

	[Test]
	public void PipeStatusReportsActiveSubscriptions()
	{
		var session = new ReusablePipeSession("pipe-name", _ => { });
		session.StartSubscription("screenshot");
		object? response = null;

		PipeStatusCommand.Process(new PipeStatusCommandRequest(), CreateCommand(new PipeStatusCommandRequest(), value => response = value), "pipe-name", session);

		dynamic status = response!;
		Assert.True((bool) status.IsSending);
		Assert.AreEqual(1, status.ActiveSubscriptions.Length);
		Assert.AreEqual("screenshot", status.ActiveSubscriptions[0].Kind.ToString());
	}

	[Test]
	public void ConnectionScopedSubscriptionsStopWhenDisconnectIsReported()
	{
		var session = new ReusablePipeSession("pipe-name", _ => { });
		var subscription = session.StartSubscription(
			"event-log",
			"connection-1",
			_ => true,
			50,
			new string[0],
			"png",
			targetId: null);
		Assert.AreEqual(1, session.ActiveSubscriptions.Count);

		session.StopSubscriptionsForConnection("connection-1");

		Assert.AreEqual(0, session.ActiveSubscriptions.Count);
		Assert.True(subscription.IsCancellationRequested);
	}

	[Test]
	public async Task StreamBackgroundTaskStopsAfterExplicitStop()
	{
		var session = new ReusablePipeSession("pipe-name", _ => { });
		var writes = 0;
		var subscription = session.StartSubscription(
			"event-log",
			"connection-1",
			_ =>
			{
				Interlocked.Increment(ref writes);
				return true;
			},
			50,
			new string[0],
			"png",
			targetId: null);

		await WaitUntil(() => Volatile.Read(ref writes) > 0);
		Assert.True(session.StopSubscription(subscription.SubscriptionId));
		var writesAfterStop = Volatile.Read(ref writes);

		await Task.Delay(150);

		Assert.AreEqual(0, session.ActiveSubscriptions.Count);
		Assert.True(subscription.IsCancellationRequested);
		Assert.AreEqual(writesAfterStop, Volatile.Read(ref writes));
	}

	[Test]
	public async Task StreamBackgroundTaskStopsAfterDisconnect()
	{
		var session = new ReusablePipeSession("pipe-name", _ => { });
		var writes = 0;
		var subscription = session.StartSubscription(
			"event-log",
			"connection-1",
			_ =>
			{
				Interlocked.Increment(ref writes);
				return true;
			},
			50,
			new string[0],
			"png",
			targetId: null);

		await WaitUntil(() => Volatile.Read(ref writes) > 0);
		session.StopSubscriptionsForConnection("connection-1");
		var writesAfterDisconnect = Volatile.Read(ref writes);

		await Task.Delay(150);

		Assert.AreEqual(0, session.ActiveSubscriptions.Count);
		Assert.True(subscription.IsCancellationRequested);
		Assert.AreEqual(writesAfterDisconnect, Volatile.Read(ref writes));
	}

	[Test]
	public async Task StreamWriteLockKeepsPackedMessagesLengthFramedUnderConcurrentWrites()
	{
		var writeLock = new StreamWriteLock();
		using var stream = new MemoryStream();

		var tasks = Enumerable.Range(0, 50)
			.Select(i => Task.Run(() => writeLock.TryWrite(stream, new StreamMessage("subscription", "event-log", i, new { Index = i }))))
			.ToArray();

		await Task.WhenAll(tasks);

		stream.Position = 0;
		for (var i = 0; i < 50; i++)
		{
			var frame = MessagePacker.ReadFrame(stream);
			Assert.True(frame.HasFrame);
			dynamic unpacked = frame.Message!;
			Assert.AreEqual("event-log", unpacked.Kind.ToString());
		}

		Assert.False(MessagePacker.ReadFrame(stream).HasFrame);
	}

	[Test]
	public async Task ReusablePipeSessionEmitsStreamMessagesBeforeStopCommand()
	{
		var pipeName = $"wpfpilot-stream-test-{Guid.NewGuid()}";
		using var server = new ReusableNamedPipeServer(pipeName);
		var session = new ReusablePipeSession(pipeName, _ => { });
		var serverTask = Task.Run(() =>
		{
			var start = server.WaitForNextCommand();
			Assert.IsNotNull(start);
			var startCommand = start!.Value;
			StartSendingCommand.Process(CommandValueReader.Read<StartSendingCommandRequest>(startCommand.Value), startCommand, session);

			var stop = server.WaitForNextCommand();
			Assert.IsNotNull(stop);
			var stopCommand = stop!.Value;
			StopSendingCommand.Process(CommandValueReader.Read<StopSendingCommandRequest>(stopCommand.Value), stopCommand, session);
		});

		using var client = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut);
		await Task.Run(() => client.Connect(5_000));

		await MessagePacker.WriteFrameAsync(client, new Dictionary<string, object>
		{
			["Kind"] = nameof(StartSendingCommand),
			["StreamKind"] = "event-log",
			["IntervalMs"] = 50,
		});

		dynamic started = await ReadFrameWithTimeout(client);
		Assert.AreEqual("started", started.Status.ToString());
		var subscriptionId = started.SubscriptionId.ToString();
		await WaitUntil(() =>
		{
			var subscriptions = session.ActiveSubscriptions;
			return subscriptions.Count == 1 && subscriptions[0].Completion is not null;
		});
		Assert.IsNotNull(session.ActiveSubscriptions[0].Completion);

		dynamic message = await ReadFrameWithTimeout(client);
		Assert.AreEqual("event-log", message.Kind.ToString());
		Assert.AreEqual(subscriptionId, message.SubscriptionId.ToString());
		Assert.AreEqual(1, (int) message.Sequence);

		await MessagePacker.WriteFrameAsync(client, new Dictionary<string, object>
		{
			["Kind"] = nameof(StopSendingCommand),
			["SubscriptionId"] = subscriptionId,
		});

		dynamic stopped = await ReadFrameWithTimeout(client);
		Assert.AreEqual("stopped", stopped.Status.ToString());
		await serverTask;
	}

	private static NamedPipeServer.Command CreateCommand(object value, System.Action<object> respond)
	{
		return new NamedPipeServer.Command
		{
			Value = value,
			Respond = response => respond(response),
			CheckHasResponded = () => false,
		};
	}

	private static async Task WaitUntil(Func<bool> condition)
	{
		var stopAt = DateTimeOffset.UtcNow.AddSeconds(2);
		while (DateTimeOffset.UtcNow < stopAt)
		{
			if (condition())
				return;

			await Task.Delay(10);
		}

		Assert.Fail("Timed out waiting for the stream background task.");
	}

	private static async Task<object> ReadFrameWithTimeout(NamedPipeClientStream stream)
	{
		var readTask = MessagePacker.ReadFrameAsync(stream);
		var completedTask = await Task.WhenAny(readTask, Task.Delay(5_000));
		if (completedTask != readTask)
			Assert.Fail("Timed out reading a packed pipe frame.");

		var frame = await readTask;
		Assert.True(frame.HasFrame);
		return frame.Message!;
	}
}
