namespace WpfPilot.Tests;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using WpfPilot.AppDriverPayload;
using WpfPilot.AppDriverPayload.Commands;
using WpfPilot.AppDriverPayload.Streaming;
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

		StartSendingCommand.Process(CreateCommand(
			new Dictionary<string, object> { ["StreamKind"] = "visual-tree" },
			response => startResponse = response), session);

		Assert.AreEqual(1, session.ActiveSubscriptions.Count);
		dynamic started = startResponse!;
		Assert.AreEqual("started", started.Status.ToString());
		Assert.AreEqual("visual-tree", started.StreamKind.ToString());

		StopSendingCommand.Process(CreateCommand(
			new Dictionary<string, object> { ["SubscriptionId"] = started.SubscriptionId.ToString() },
			response => stopResponse = response), session);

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

		PipeStatusCommand.Process(CreateCommand(new Dictionary<string, object>(), value => response = value), "pipe-name", session);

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
	public async Task StreamWriteLockKeepsPackedMessagesLineFramedUnderConcurrentWrites()
	{
		var writeLock = new StreamWriteLock();
		using var stream = new MemoryStream();
		using var writer = new StreamWriter(stream);

		var tasks = Enumerable.Range(0, 50)
			.Select(i => Task.Run(() => writeLock.TryWrite(writer, new StreamMessage("subscription", "event-log", i, DateTimeOffset.UtcNow, new { Index = i }))))
			.ToArray();

		await Task.WhenAll(tasks);
		writer.Flush();

		stream.Position = 0;
		using var reader = new StreamReader(stream);
		var lines = reader.ReadToEnd()
			.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);

		Assert.AreEqual(50, lines.Length);
		foreach (var line in lines)
		{
			dynamic unpacked = MessagePacker.Unpack(line);
			Assert.AreEqual("event-log", unpacked.Kind.ToString());
		}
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
}
