namespace WpfPilot.Tests;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using NUnit.Framework;
using WpfPilot.AppDriverPayload.Commands;
using WpfPilot.Interop;

[TestFixture]
public sealed class ProtocolCommandTests : AppTestBase
{
	[OneTimeSetUp]
	public override void Setup()
	{
		base.Setup();
		ExePath = $"../../../../../WpfPilot.ExampleApp/bin/x86/Release/net8.0-windows/WpfPilot.ExampleApp.exe";
		ExePath = System.IO.Path.GetFullPath(ExePath);
		Assert.True(System.IO.File.Exists(ExePath), $"Could not find ExampleApp at {ExePath}. Ensure the project has been compiled.");
	}

	[Test]
	public void ReusableProtocolCommandsRespondAgainstExampleApp()
	{
		var process = Process.Start(new ProcessStartInfo(ExePath));
		Assert.IsNotNull(process);

		var pipeName = $"wpfpilot-protocol-test-{process!.Id}-{Guid.NewGuid()}";
		var options = new AppDriverOptions
		{
			OwnsProcess = false,
			PayloadStartupArguments = "mode=ReusableCli",
			PipeName = pipeName,
			ReusesPipe = true,
		};

		try
		{
			dynamic hello = SendCommand(process, options, CreateCommand(nameof(HelloCommand)));
			Assert.AreEqual(HelloCommand.ProtocolVersion, (int) hello.ProtocolVersion);
			Assert.AreEqual(pipeName, hello.PipeName.ToString());
			Assert.True((bool) hello.IsReusable);

			dynamic ping = SendCommand(process, options, CreateCommand(nameof(PingCommand), timeoutMs: 5_000));
			Assert.Greater((int) ping.RootCount, 0);
			Assert.GreaterOrEqual((int) ping.NodeCount, 0);

			dynamic status = SendCommand(process, options, CreateCommand(nameof(PipeStatusCommand)));
			Assert.AreEqual(pipeName, status.PipeName.ToString());
			Assert.True((bool) status.IsReusable);
			Assert.GreaterOrEqual((int) status.TotalCommandsHandled, 3);

			process.Refresh();
			Assert.False(process.HasExited);
		}
		finally
		{
			process!.Refresh();
			if (!process.HasExited)
			{
				process.Kill();
				process.WaitForExit();
			}
		}
	}

	private static dynamic SendCommand(Process process, AppDriverOptions options, object command)
	{
		using var connection = AppConnection.CreateInjected(new WpfProcess(process), options);
		return connection.Channel.GetResponse(command)!;
	}

	private static Dictionary<string, object> CreateCommand(string kind, int? timeoutMs = null)
	{
		var command = new Dictionary<string, object>
		{
			["Kind"] = kind,
		};

		if (timeoutMs.HasValue)
			command["TimeoutMs"] = timeoutMs.Value;

		return command;
	}

	private string ExePath { get; set; } = string.Empty;
}
