namespace WpfPilot.Cli.Tests;

using System;
using System.Collections.Generic;
using System.CommandLine;
using System.IO;
using System.Text.Json;
using System.Threading;
using NUnit.Framework;
using WpfPilot.Cli.Commands;
using WpfPilot.Cli.Connection;
using WpfPilot.Cli.Output;
using WpfPilot.Cli.Targeting;

[TestFixture]
public sealed class StreamCommandHandlerTests
{
	[Test]
	public void StreamVisualTreePrintsStartMessagesAndStopEnvelopes()
	{
		var definition = CliRootCommand.Create();
		var output = new StringWriter();
		var session = new FakeStreamingSession(
			new { SubscriptionId = "sub-1", StreamKind = "visual-tree", Status = "started" },
			new { SubscriptionId = "sub-1", Kind = "visual-tree", Sequence = 1, Data = new { NodeCount = 2 } });

		var exitCode = new StreamCommandHandler(
				definition.Options,
				definition.StreamOptions,
				"stream visual-tree",
				"visual-tree",
				sessionFactory: FakeSessionFactory.Returning(session),
				output: output,
				responseFactory: FixedTime())
			.Invoke(Parse(definition.Root, "stream visual-tree --pid 123 --duration-ms 100 --interval-ms 50 --props Name,Text"));

		Assert.AreEqual(0, exitCode);
		Assert.AreEqual("StartSendingCommand", session.StartCommand["Kind"]);
		Assert.AreEqual("visual-tree", session.StartCommand["StreamKind"]);
		Assert.AreEqual(50, session.StartCommand["IntervalMs"]);
		Assert.AreEqual("sub-1", session.StreamConnection.StoppedSubscriptionId);

		var lines = output.ToString().Split(new[] { Environment.NewLine }, StringSplitOptions.RemoveEmptyEntries);
		Assert.AreEqual(3, lines.Length);

		using var start = JsonDocument.Parse(lines[0]);
		Assert.True(start.RootElement.GetProperty("ok").GetBoolean());
		Assert.AreEqual("started", start.RootElement.GetProperty("data").GetProperty("status").GetString());

		using var message = JsonDocument.Parse(lines[1]);
		Assert.AreEqual("visual-tree", message.RootElement.GetProperty("data").GetProperty("streamKind").GetString());
		Assert.AreEqual(1, message.RootElement.GetProperty("data").GetProperty("message").GetProperty("sequence").GetInt32());

		using var stop = JsonDocument.Parse(lines[2]);
		Assert.AreEqual("stopped", stop.RootElement.GetProperty("data").GetProperty("status").GetString());
	}

	[Test]
	public void StreamRequiresKind()
	{
		var definition = CliRootCommand.Create();
		var output = new StringWriter();

		var exitCode = new StreamCommandHandler(
				definition.Options,
				definition.StreamOptions,
				"stream",
				null,
				output: output,
				responseFactory: FixedTime())
			.Invoke(Parse(definition.Root, "stream --pid 123"));

		Assert.AreEqual(1, exitCode);
		using var json = JsonDocument.Parse(output.ToString());
		Assert.AreEqual("invalid-arguments", json.RootElement.GetProperty("error").GetProperty("code").GetString());
	}

	[Test]
	public void StreamDurationExpirySendsStopWhenReadTimesOut()
	{
		var definition = CliRootCommand.Create();
		var output = new StringWriter();
		var session = new FakeStreamingSession(
			new { SubscriptionId = "sub-timeout", StreamKind = "event-log", Status = "started" },
			timeoutWhenEmpty: true);

		var exitCode = new StreamCommandHandler(
				definition.Options,
				definition.StreamOptions,
				"stream event-log",
				"event-log",
				sessionFactory: FakeSessionFactory.Returning(session),
				output: output,
				responseFactory: FixedTime())
			.Invoke(Parse(definition.Root, "stream event-log --pid 123 --duration-ms 100 --interval-ms 50 --timeout-ms 500"));

		Assert.AreEqual(0, exitCode, output.ToString());
		Assert.AreEqual("sub-timeout", session.StreamConnection.StoppedSubscriptionId);
		var lines = output.ToString().Split(new[] { Environment.NewLine }, StringSplitOptions.RemoveEmptyEntries);
		Assert.AreEqual(2, lines.Length);
		using var stop = JsonDocument.Parse(lines[1]);
		Assert.AreEqual("stopped", stop.RootElement.GetProperty("data").GetProperty("status").GetString());
	}

	[Test]
	public void StreamCancellationSendsStopBeforeExit()
	{
		var definition = CliRootCommand.Create();
		var output = new StringWriter();
		using var cancellation = new CancellationTokenSource();
		cancellation.Cancel();
		var session = new FakeStreamingSession(
			new { SubscriptionId = "sub-cancel", StreamKind = "event-log", Status = "started" });

		var exitCode = new StreamCommandHandler(
				definition.Options,
				definition.StreamOptions,
				"stream event-log",
				"event-log",
				sessionFactory: FakeSessionFactory.Returning(session),
				output: output,
				responseFactory: FixedTime(),
				cancellationToken: cancellation.Token)
			.Invoke(Parse(definition.Root, "stream event-log --pid 123 --duration-ms 0 --interval-ms 50"));

		Assert.AreEqual(0, exitCode, output.ToString());
		Assert.AreEqual("sub-cancel", session.StreamConnection.StoppedSubscriptionId);
		var lines = output.ToString().Split(new[] { Environment.NewLine }, StringSplitOptions.RemoveEmptyEntries);
		Assert.AreEqual(2, lines.Length);
		using var stop = JsonDocument.Parse(lines[1]);
		Assert.AreEqual("stopped", stop.RootElement.GetProperty("data").GetProperty("status").GetString());
	}

	private static ParseResult Parse(RootCommand root, string commandLine)
	{
		var result = root.Parse(commandLine, new ParserConfiguration());
		Assert.IsEmpty(result.Errors);
		return result;
	}

	private static CliResponseFactory FixedTime()
	{
		return new CliResponseFactory(() => new DateTimeOffset(2026, 5, 8, 12, 0, 0, TimeSpan.Zero));
	}

	private sealed class FakeSessionFactory : ICliAppSessionFactory
	{
		private FakeSessionFactory(FakeStreamingSession session)
		{
			Session = session;
		}

		public static FakeSessionFactory Returning(FakeStreamingSession session)
		{
			return new FakeSessionFactory(session);
		}

		public ICliAppSession Attach(TargetSelector selector, CliAttachOptions options, TargetResolver targetResolver)
		{
			return Session;
		}

		private FakeStreamingSession Session { get; }
	}

	private sealed class FakeStreamingSession : ICliStreamingAppSession
	{
		public FakeStreamingSession(object initialResponse, params object[] messages)
			: this(initialResponse, timeoutWhenEmpty: false, messages)
		{
		}

		public FakeStreamingSession(object initialResponse, bool timeoutWhenEmpty, params object[] messages)
		{
			StreamConnection = new FakeStreamConnection(initialResponse, messages, timeoutWhenEmpty);
		}

		public void Dispose()
		{
		}

		public dynamic Send(IReadOnlyDictionary<string, object> command, int timeoutMs)
		{
			throw new NotSupportedException();
		}

		public ICliStreamConnection StartStream(IReadOnlyDictionary<string, object> command, int timeoutMs)
		{
			StartCommand = command;
			return StreamConnection;
		}

		public TargetInfo Target { get; } = new(123, "Example", "Main", "x64", "Example.exe", true);
		public string PipeName { get; } = "wpfpilot-cli-v1-pid-123";
		public dynamic Hello { get; } = new { IsReusable = true };
		public bool IsReusable { get; } = true;
		public IReadOnlyDictionary<string, object> StartCommand { get; private set; } = new Dictionary<string, object>();
		public FakeStreamConnection StreamConnection { get; }
	}

	private sealed class FakeStreamConnection : ICliStreamConnection
	{
		public FakeStreamConnection(object initialResponse, IReadOnlyList<object> messages, bool timeoutWhenEmpty)
		{
			InitialResponse = initialResponse;
			Messages = new Queue<object>(messages);
			TimeoutWhenEmpty = timeoutWhenEmpty;
		}

		public void Dispose()
		{
		}

		public dynamic? ReadNext(int timeoutMs)
		{
			if (Messages.Count != 0)
				return Messages.Dequeue();

			if (TimeoutWhenEmpty)
				throw new TimeoutException("The operation has timed out.");

			return null;
		}

		public dynamic? Stop(string subscriptionId, int timeoutMs)
		{
			StoppedSubscriptionId = subscriptionId;
			return new { SubscriptionId = subscriptionId, Status = "stopped" };
		}

		public dynamic InitialResponse { get; }
		public string? StoppedSubscriptionId { get; private set; }

		private Queue<object> Messages { get; }
		private bool TimeoutWhenEmpty { get; }
	}
}
