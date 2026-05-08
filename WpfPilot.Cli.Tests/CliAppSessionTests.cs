namespace WpfPilot.Cli.Tests;

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using NUnit.Framework;
using WpfPilot.AppDriverPayload.Commands;
using WpfPilot.Cli.Connection;
using WpfPilot.Cli.Targeting;
using WpfPilot.Interop;

[TestFixture]
public sealed class CliAppSessionTests
{
	[Test]
	public async Task AttachConnectsToExistingReusablePipeWhenInjectionIsDisabled()
	{
		var pipeId = $"existing-{Guid.NewGuid()}";
		var pipeName = CliPipeName.ForProcess(Environment.ProcessId, pipeId);
		using var server = new ReusableNamedPipeServer(pipeName);
		var serverTask = Task.Run(() => ServeHelloAndPing(server, pipeName));
		var selector = new TargetSelector(Environment.ProcessId, null, null, pipeId);
		var resolver = CreateResolver(Environment.ProcessId);

		using var session = CliAppSession.Attach(
			selector,
			new CliAttachOptions
			{
				AllowInject = false,
				PipeId = pipeId,
				TimeoutMs = 500,
			},
			resolver);

		Assert.AreEqual(pipeName, session.PipeName);
		Assert.True(session.IsReusable);

		dynamic ping = session.Send(CliAppSession.CreateCommand("PingCommand"), 5_000);
		Assert.AreEqual(1, Convert.ToInt32(((IReadOnlyDictionary<string, object>) ping)["RootCount"]));

		await serverTask;
	}

	[Test]
	public void AttachFailsWhenPipeUnavailableAndInjectionIsDisabled()
	{
		var pipeId = $"missing-{Guid.NewGuid()}";
		var selector = new TargetSelector(Environment.ProcessId, null, null, pipeId);
		var options = new CliAttachOptions
		{
			AllowInject = false,
			PipeId = pipeId,
			TimeoutMs = 25,
		};

		var exception = Assert.Throws<CliAppSessionException>(() => CliAppSession.Attach(selector, options, CreateResolver(Environment.ProcessId)));

		Assert.AreEqual("pipe-failed", exception!.Code);
	}

	[Test]
	public async Task TargetErrorResponsesBecomeCliAppSessionExceptions()
	{
		var pipeId = $"target-error-{Guid.NewGuid()}";
		var pipeName = CliPipeName.ForProcess(Environment.ProcessId, pipeId);
		using var server = new ReusableNamedPipeServer(pipeName);
		var serverTask = Task.Run(() => ServeHelloAndError(server, pipeName));
		var selector = new TargetSelector(Environment.ProcessId, null, null, pipeId);
		var resolver = CreateResolver(Environment.ProcessId);

		using var session = CliAppSession.Attach(
			selector,
			new CliAttachOptions
			{
				AllowInject = false,
				PipeId = pipeId,
				TimeoutMs = 500,
			},
			resolver);

		var exception = Assert.Throws<CliAppSessionException>(() => session.Send(CliAppSession.CreateCommand("ClickCommand"), 5_000));

		Assert.AreEqual("protocol-error", exception!.Code);
		StringAssert.Contains("target failure", exception.Message);
		await serverTask;
	}

	private static void ServeHelloAndPing(ReusableNamedPipeServer server, string pipeName)
	{
		var hello = server.WaitForNextCommand();
		Assert.IsNotNull(hello);
		Assert.AreEqual(nameof(HelloCommand), GetKind(hello!.Value.Value));
		hello.Value.Respond(new Dictionary<string, object>
		{
			["ProtocolVersion"] = HelloCommand.ProtocolVersion,
			["PayloadVersion"] = "test",
			["PipeName"] = pipeName,
			["IsReusable"] = true,
		});

		var ping = server.WaitForNextCommand();
		Assert.IsNotNull(ping);
		Assert.AreEqual("PingCommand", GetKind(ping!.Value.Value));
		ping.Value.Respond(new Dictionary<string, object>
		{
			["RootCount"] = 1,
			["NodeCount"] = 1,
		});
	}

	private static void ServeHelloAndError(ReusableNamedPipeServer server, string pipeName)
	{
		var hello = server.WaitForNextCommand();
		Assert.IsNotNull(hello);
		Assert.AreEqual(nameof(HelloCommand), GetKind(hello!.Value.Value));
		hello.Value.Respond(new Dictionary<string, object>
		{
			["ProtocolVersion"] = HelloCommand.ProtocolVersion,
			["PayloadVersion"] = "test",
			["PipeName"] = pipeName,
			["IsReusable"] = true,
		});

		var command = server.WaitForNextCommand();
		Assert.IsNotNull(command);
		command!.Value.Respond(new Dictionary<string, object>
		{
			["Error"] = "target failure",
		});
	}

	private static string GetKind(dynamic value)
	{
		return value is IDictionary<string, object> dictionary ? dictionary["Kind"].ToString()! : value.Kind.ToString();
	}

	private static TargetResolver CreateResolver(int processId)
	{
		return new TargetResolver(new FakeProcessSnapshotSource(new TargetInfo(
			processId,
			"CurrentProcess",
			null,
			"x64",
			"dotnet",
			true)));
	}

	private sealed class FakeProcessSnapshotSource : IProcessSnapshotSource
	{
		public FakeProcessSnapshotSource(TargetInfo process)
		{
			Process = process;
		}

		public IReadOnlyList<TargetInfo> GetProcesses()
		{
			return new[] { Process };
		}

		public TargetInfo? GetProcess(int pid)
		{
			return Process.Pid == pid ? Process : null;
		}

		private TargetInfo Process { get; }
	}
}
