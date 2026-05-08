namespace WpfPilot.Cli.Tests;

using System;
using System.Collections.Generic;
using System.CommandLine;
using System.IO;
using System.Text.Json;
using NUnit.Framework;
using WpfPilot.Cli.Commands;
using WpfPilot.Cli.Connection;
using WpfPilot.Cli.Output;
using WpfPilot.Cli.Targeting;

[TestFixture]
public sealed class ProtocolCommandHandlerTests
{
	[Test]
	public void PingWritesSuccessEnvelopeWithTargetMetadata()
	{
		var harness = CreateHarness();
		var session = new FakeSession(new Dictionary<string, object>
		{
			["rootCount"] = 1,
			["nodeCount"] = 3,
		});
		var factory = FakeSessionFactory.Returning(session);
		var output = new StringWriter();
		var error = new StringWriter();

		var exitCode = new PingCommandHandler(harness.Options, sessionFactory: factory, output: output, error: error, responseFactory: FixedTimeResponseFactory())
			.Invoke(Parse(harness.Root, "ping --pid 123 --pipe-id existing --no-inject"));

		Assert.AreEqual(0, exitCode);
		CollectionAssert.AreEqual(new[] { "PingCommand" }, session.CommandKinds);
		Assert.False(factory.LastOptions!.AllowInject);
		Assert.AreEqual("existing", factory.LastOptions.PipeId);
		Assert.AreEqual(string.Empty, error.ToString());

		using var json = JsonDocument.Parse(output.ToString());
		Assert.True(json.RootElement.GetProperty("ok").GetBoolean());
		Assert.AreEqual("ping", json.RootElement.GetProperty("command").GetString());
		Assert.AreEqual(123, json.RootElement.GetProperty("target").GetProperty("pid").GetInt32());
		Assert.AreEqual(1, json.RootElement.GetProperty("data").GetProperty("rootCount").GetInt32());
	}

	[Test]
	public void PipeStatusWritesSuccessEnvelopeWithTargetMetadata()
	{
		var harness = CreateHarness();
		var session = new FakeSession(new Dictionary<string, object>
		{
			["pipeName"] = "wpfpilot-cli-v1-pid-123",
			["isReusable"] = true,
			["isBusy"] = false,
			["isSending"] = false,
			["activeSubscriptions"] = Array.Empty<string>(),
			["totalCommandsHandled"] = 7,
			["idleMode"] = "waiting-for-client-or-command",
		});
		var output = new StringWriter();

		var exitCode = new PipeStatusCommandHandler(
				harness.Options,
				sessionFactory: FakeSessionFactory.Returning(session),
				output: output,
				responseFactory: FixedTimeResponseFactory())
			.Invoke(Parse(harness.Root, "pipe status --pid 123"));

		Assert.AreEqual(0, exitCode);
		CollectionAssert.AreEqual(new[] { "PipeStatusCommand" }, session.CommandKinds);

		using var json = JsonDocument.Parse(output.ToString());
		Assert.True(json.RootElement.GetProperty("ok").GetBoolean());
		Assert.AreEqual("pipe status", json.RootElement.GetProperty("command").GetString());
		Assert.False(json.RootElement.GetProperty("data").GetProperty("isBusy").GetBoolean());
		Assert.AreEqual(7, json.RootElement.GetProperty("data").GetProperty("totalCommandsHandled").GetInt32());
	}

	[Test]
	public void NoInjectPipeFailureWritesDocumentedErrorEnvelope()
	{
		var harness = CreateHarness();
		var output = new StringWriter();
		var error = new StringWriter();
		var factory = FakeSessionFactory.Throwing(new CliAppSessionException("pipe-failed", "Reusable target pipe is not active."));

		var exitCode = new PingCommandHandler(harness.Options, sessionFactory: factory, output: output, error: error, responseFactory: FixedTimeResponseFactory())
			.Invoke(Parse(harness.Root, "ping --pid 123 --no-inject"));

		Assert.AreEqual(5, exitCode);
		Assert.False(factory.LastOptions!.AllowInject);
		Assert.AreEqual(string.Empty, error.ToString());
		using var json = JsonDocument.Parse(output.ToString());
		Assert.False(json.RootElement.GetProperty("ok").GetBoolean());
		Assert.AreEqual("pipe-failed", json.RootElement.GetProperty("error").GetProperty("code").GetString());
		StringAssert.DoesNotContain("Exception", output.ToString());
	}

	[Test]
	public void InjectionFailureWritesDocumentedErrorEnvelope()
	{
		var harness = CreateHarness();
		var output = new StringWriter();
		var factory = FakeSessionFactory.Throwing(new CliAppSessionException("injection-failed", "Could not inject reusable payload."));

		var exitCode = new PingCommandHandler(harness.Options, sessionFactory: factory, output: output, responseFactory: FixedTimeResponseFactory())
			.Invoke(Parse(harness.Root, "ping --pid 123"));

		Assert.AreEqual(4, exitCode);
		Assert.True(factory.LastOptions!.AllowInject);
		using var json = JsonDocument.Parse(output.ToString());
		Assert.AreEqual("injection-failed", json.RootElement.GetProperty("error").GetProperty("code").GetString());
	}

	[Test]
	public void PipeBusyWritesDocumentedErrorEnvelope()
	{
		var harness = CreateHarness();
		var output = new StringWriter();
		var factory = FakeSessionFactory.Throwing(new CliAppSessionException("pipe-busy", "The reusable pipe is already serving another command."));

		var exitCode = new PipeStatusCommandHandler(harness.Options, sessionFactory: factory, output: output, responseFactory: FixedTimeResponseFactory())
			.Invoke(Parse(harness.Root, "pipe status --pid 123"));

		Assert.AreEqual(10, exitCode);
		using var json = JsonDocument.Parse(output.ToString());
		Assert.AreEqual("pipe status", json.RootElement.GetProperty("command").GetString());
		Assert.AreEqual("pipe-busy", json.RootElement.GetProperty("error").GetProperty("code").GetString());
	}

	private static CliRootCommandDefinition CreateHarness()
	{
		return CliRootCommand.Create();
	}

	private static ParseResult Parse(RootCommand root, string commandLine)
	{
		var result = root.Parse(commandLine, new ParserConfiguration());
		Assert.IsEmpty(result.Errors);
		return result;
	}

	private static CliResponseFactory FixedTimeResponseFactory()
	{
		return new CliResponseFactory(() => new DateTimeOffset(2026, 5, 8, 12, 0, 0, TimeSpan.Zero));
	}

	private sealed class FakeSessionFactory : ICliAppSessionFactory
	{
		private FakeSessionFactory(Func<ICliAppSession> attach)
		{
			AttachImpl = attach;
		}

		public static FakeSessionFactory Returning(ICliAppSession session)
		{
			return new FakeSessionFactory(() => session);
		}

		public static FakeSessionFactory Throwing(Exception exception)
		{
			return new FakeSessionFactory(() => throw exception);
		}

		public ICliAppSession Attach(TargetSelector selector, CliAttachOptions options, TargetResolver targetResolver)
		{
			LastSelector = selector;
			LastOptions = options;
			return AttachImpl();
		}

		public TargetSelector? LastSelector { get; private set; }
		public CliAttachOptions? LastOptions { get; private set; }

		private Func<ICliAppSession> AttachImpl { get; }
	}

	private sealed class FakeSession : ICliAppSession
	{
		public FakeSession(object response)
		{
			Response = response;
		}

		public void Dispose()
		{
		}

		public dynamic Send(IReadOnlyDictionary<string, object> command, int timeoutMs)
		{
			CommandKinds.Add(command["Kind"].ToString()!);
			return Response;
		}

		public TargetInfo Target { get; } = new(123, "Example", "Main", "x64", "Example.exe", true);
		public string PipeName { get; } = "wpfpilot-cli-v1-pid-123";
		public dynamic Hello { get; } = new { IsReusable = true };
		public bool IsReusable { get; } = true;
		public List<string> CommandKinds { get; } = new();

		private object Response { get; }
	}
}
