namespace WpfPilot.Cli.Tests;

using System;
using System.Collections.Generic;
using System.Diagnostics;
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

	[Test]
	public async Task DisposeDoesNotKillTargetOrReusableListener()
	{
		var pipeId = $"dispose-{Guid.NewGuid()}";
		var pipeName = CliPipeName.ForProcess(Environment.ProcessId, pipeId);
		using var server = new ReusableNamedPipeServer(pipeName);
		var serverTask = Task.Run(() => ServeHelloHelloAndPing(server, pipeName));
		var selector = new TargetSelector(Environment.ProcessId, null, null, pipeId);
		var resolver = CreateResolver(Environment.ProcessId);
		var options = new CliAttachOptions
		{
			AllowInject = false,
			PipeId = pipeId,
			TimeoutMs = 500,
		};

		var firstSession = CliAppSession.Attach(selector, options, resolver);
		firstSession.Dispose();
		Assert.Throws<ObjectDisposedException>(() => firstSession.Send(CliAppSession.CreateCommand("PingCommand"), 500));

		using var secondSession = CliAppSession.Attach(selector, options, resolver);
		dynamic ping = secondSession.Send(CliAppSession.CreateCommand("PingCommand"), 5_000);

		Assert.AreEqual(1, Convert.ToInt32(((IReadOnlyDictionary<string, object>) ping)["RootCount"]));
		using var currentProcess = Process.GetCurrentProcess();
		Assert.False(currentProcess.HasExited);
		await serverTask;
	}

	[Test]
	public void AttachMapsExitedProcessToTargetExited()
	{
		var pid = int.MaxValue;
		var pipeId = $"attach-exited-{Guid.NewGuid()}";
		var selector = new TargetSelector(pid, null, null, pipeId);
		var options = new CliAttachOptions
		{
			AllowInject = false,
			PipeId = pipeId,
			TimeoutMs = 500,
		};

		var exception = Assert.Throws<CliAppSessionException>(() => CliAppSession.Attach(selector, options, CreateResolver(pid)));

		Assert.AreEqual("target-exited", exception!.Code);
	}

	[Test]
	public async Task SendMapsExitedProcessToTargetExited()
	{
		var targetProcess = StartSleepProcess();
		try
		{
			var pipeId = $"send-exited-{Guid.NewGuid()}";
			var pipeName = CliPipeName.ForProcess(targetProcess.Id, pipeId);
			using var server = new ReusableNamedPipeServer(pipeName);
			var serverTask = Task.Run(() => ServeHelloAndDisconnect(server, pipeName));
			var selector = new TargetSelector(targetProcess.Id, null, null, pipeId);
			var resolver = CreateResolver(targetProcess.Id);

			using var session = CliAppSession.Attach(
				selector,
				new CliAttachOptions
				{
					AllowInject = false,
					PipeId = pipeId,
					TimeoutMs = 500,
				},
				resolver);

			KillProcess(targetProcess);

			var exception = Assert.Throws<CliAppSessionException>(() => session.Send(CliAppSession.CreateCommand("PingCommand"), 500));

			Assert.AreEqual("target-exited", exception!.Code);
			await serverTask;
		}
		finally
		{
			StopProcess(targetProcess);
		}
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

	private static void ServeHelloHelloAndPing(ReusableNamedPipeServer server, string pipeName)
	{
		RespondHello(server, pipeName);
		RespondHello(server, pipeName);

		var ping = server.WaitForNextCommand();
		Assert.IsNotNull(ping);
		Assert.AreEqual("PingCommand", GetKind(ping!.Value.Value));
		ping.Value.Respond(new Dictionary<string, object>
		{
			["RootCount"] = 1,
			["NodeCount"] = 1,
		});
	}

	private static void RespondHello(ReusableNamedPipeServer server, string pipeName)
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
	}

	private static void ServeHelloAndDisconnect(ReusableNamedPipeServer server, string pipeName)
	{
		RespondHello(server, pipeName);

		var command = server.WaitForNextCommand();
		Assert.IsNull(command);
	}

	private static string GetKind(dynamic value)
	{
		return value is IDictionary<string, object> dictionary ? dictionary["Kind"].ToString()! : value.Kind.ToString();
	}

	private static Process StartSleepProcess()
	{
		var processStartInfo = new ProcessStartInfo("powershell.exe")
		{
			CreateNoWindow = true,
			UseShellExecute = false,
		};
		processStartInfo.ArgumentList.Add("-NoProfile");
		processStartInfo.ArgumentList.Add("-Command");
		processStartInfo.ArgumentList.Add("Start-Sleep -Seconds 30");

		var process = Process.Start(processStartInfo);
		Assert.IsNotNull(process);
		return process!;
	}

	private static void KillProcess(Process process)
	{
		try
		{
			process.Refresh();
			if (!process.HasExited)
			{
				process.Kill(entireProcessTree: true);
				process.WaitForExit(5_000);
			}
		}
		catch (InvalidOperationException)
		{
		}
	}

	private static void StopProcess(Process process)
	{
		KillProcess(process);
		process.Dispose();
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
