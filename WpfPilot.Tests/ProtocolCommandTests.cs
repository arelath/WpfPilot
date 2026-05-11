namespace WpfPilot.Tests;

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using NUnit.Framework;
using WpfPilot.AppDriverPayload.Commands;
using WpfPilot.Interop;
using WpfPilot.Tests.TestUtility;

[TestFixture]
public sealed class ProtocolCommandTests : AppTestBase
{
	[OneTimeSetUp]
	public override void Setup()
	{
		base.Setup();
		ExePath = $"../../../../../WpfPilot.ExampleApp/bin/{CurrentPlatform}/Debug/{CurrentFramework.GetVersion()}/WpfPilot.ExampleApp.exe";
		ExePath = Path.GetFullPath(ExePath);
		Assert.True(File.Exists(ExePath), $"Could not find ExampleApp at {ExePath}. Ensure the project has been compiled for Platform={CurrentPlatform}.");
	}

	[Test]
	public void ReusableProtocolCommandsRespondAgainstExampleApp()
	{
		var process = Process.Start(CreateStartInfo());
		Assert.IsNotNull(process);

		var pipeName = $"wpfpilot-protocol-test-{process!.Id}-{Guid.NewGuid()}";
		var options = new AppDriverOptions
		{
			DllRootDirectory = TestContext.CurrentContext.TestDirectory,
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
			Assert.False((bool) status.IsBusy);
			Assert.False((bool) status.IsSending);
			Assert.AreEqual(0, CountEnumerable(status.ActiveSubscriptions));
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

	[Test]
	public void ReusableListenerReportsIdleAfterVisualTreeSnapshot()
	{
		var process = Process.Start(CreateStartInfo());
		Assert.IsNotNull(process);

		var pipeName = $"wpfpilot-idle-test-{process!.Id}-{Guid.NewGuid()}";
		var options = new AppDriverOptions
		{
			DllRootDirectory = TestContext.CurrentContext.TestDirectory,
			OwnsProcess = false,
			PayloadStartupArguments = "mode=ReusableCli",
			PipeName = pipeName,
			ReusesPipe = true,
		};

		try
		{
			dynamic snapshot = SendCommand(process, options, CreateCommand(
				nameof(GetVisualTreeCommand),
				timeoutMs: 5_000,
				extra: new Dictionary<string, object>
				{
					["AsSnapshot"] = true,
					["PropNames"] = new[] { "Name", "IsVisible" },
				}));
			Assert.Greater((int) snapshot.Metadata["nodeCount"], 0);

			dynamic status = SendCommand(process, options, CreateCommand(nameof(PipeStatusCommand)));
			Assert.False((bool) status.IsBusy);
			Assert.False((bool) status.IsSending);
			Assert.AreEqual(0, CountEnumerable(status.ActiveSubscriptions));
			Assert.AreEqual("waiting-for-client-or-command", status.IdleMode.ToString());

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

	[Test]
	public void ReusablePayloadCommandsReadDictionaryPayloadsAgainstExampleApp()
	{
		var process = Process.Start(CreateStartInfo());
		Assert.IsNotNull(process);

		var pipeName = $"wpfpilot-command-payload-test-{process!.Id}-{Guid.NewGuid()}";
		var options = new AppDriverOptions
		{
			DllRootDirectory = TestContext.CurrentContext.TestDirectory,
			OwnsProcess = false,
			PayloadStartupArguments = "mode=ReusableCli",
			PipeName = pipeName,
			ReusesPipe = true,
		};

		try
		{
			var snapshot = (VisualTreeSnapshot) SendCommand(process, options, CreateCommand(
				nameof(GetVisualTreeCommand),
				timeoutMs: 5_000,
				extra: new Dictionary<string, object>
				{
					["AsSnapshot"] = true,
					["PropNames"] = new[] { "Name", "Text", "Content", "IsVisible", "IsEnabled" },
				}));
			var buttonId = FindTargetId(snapshot, "HelloWorldButton");
			var textBoxId = FindTargetId(snapshot, "TextBox1");

			dynamic screenshot = SendCommand(process, options, CreateCommand(nameof(ScreenshotCommand), timeoutMs: 5_000, extra: new Dictionary<string, object> { ["Format"] = "png" }));
			Assert.IsNotEmpty(screenshot.Base64Screenshot.ToString());

			dynamic elementScreenshot = SendCommand(process, options, CreateCommand(nameof(ScreenshotCommand), timeoutMs: 5_000, extra: new Dictionary<string, object> { ["Format"] = "png", ["TargetId"] = buttonId }));
			Assert.IsNotEmpty(elementScreenshot.Base64Screenshot.ToString());

			AssertSuccess(SendCommand(process, options, CreateCommand(nameof(ClickCommand), timeoutMs: 5_000, extra: new Dictionary<string, object> { ["TargetId"] = buttonId, ["MouseButton"] = "Left" })));
			AssertSuccess(SendCommand(process, options, CreateCommand(nameof(FocusCommand), timeoutMs: 5_000, extra: new Dictionary<string, object> { ["TargetId"] = textBoxId })));
			AssertSuccess(SendCommand(process, options, CreateCommand(nameof(TypeTextCommand), timeoutMs: 5_000, extra: new Dictionary<string, object> { ["TargetId"] = textBoxId, ["Text"] = "typed", ["ClearFirst"] = true })));
			AssertSuccess(SendCommand(process, options, CreateCommand(nameof(KeyPressCommand), timeoutMs: 5_000, extra: new Dictionary<string, object> { ["Keys"] = "A", ["DelayMs"] = 0 })));
			AssertSuccess(SendCommand(process, options, CreateCommand(nameof(SetPropertyCommand), timeoutMs: 5_000, extra: new Dictionary<string, object> { ["TargetId"] = textBoxId, ["PropertyName"] = "Text", ["PropertyValue"] = "set value" })));
			AssertSuccess(SendCommand(process, options, CreateCommand(nameof(KnownRoutedEventCommand), timeoutMs: 5_000, extra: new Dictionary<string, object> { ["TargetId"] = buttonId, ["EventName"] = "Click" })));
			AssertSuccess(SendCommand(process, options, CreateCommand(nameof(KnownRoutedEventCommand), timeoutMs: 5_000, extra: new Dictionary<string, object> { ["TargetId"] = buttonId, ["EventName"] = "MouseDoubleClick" })));
			AssertSuccess(SendCommand(process, options, CreateCommand(nameof(KnownOperationCommand), timeoutMs: 5_000, extra: new Dictionary<string, object> { ["TargetId"] = textBoxId, ["Operation"] = "Focus" })));

			var exception = Assert.Throws<InvalidOperationException>(() => SendCommand(process, options, CreateCommand(nameof(InvokeCommand), timeoutMs: 5_000, extra: new Dictionary<string, object> { ["TargetId"] = textBoxId, ["Code"] = "not-a-delegate" })));
			StringAssert.Contains("Cannot convert type", exception!.Message);
			StringAssert.Contains("System.Delegate", exception.Message);
			StringAssert.DoesNotContain("Missing Code property", exception.Message);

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

	private static Dictionary<string, object> CreateCommand(string kind, int? timeoutMs = null, Dictionary<string, object>? extra = null)
	{
		var command = new Dictionary<string, object>
		{
			["Kind"] = kind,
		};

		if (timeoutMs.HasValue)
			command["TimeoutMs"] = timeoutMs.Value;

		if (extra is not null)
		{
			foreach (var pair in extra)
				command[pair.Key] = pair.Value;
		}

		return command;
	}

	private static int CountEnumerable(object value)
	{
		return value is IEnumerable enumerable ? enumerable.Cast<object>().Count() : 0;
	}

	private static string FindTargetId(VisualTreeSnapshot snapshot, string name)
	{
		return snapshot.Nodes.Single(x =>
			x.Properties.TryGetValue("Name", out var value) &&
			string.Equals(value?.ToString(), name, StringComparison.Ordinal)).TargetId;
	}

	private static void AssertSuccess(dynamic response)
	{
		Assert.True((bool) response.Success);
	}

	private ProcessStartInfo CreateStartInfo()
	{
		var startInfo = new ProcessStartInfo(ExePath);
		if (CurrentPlatform == "x86")
		{
			var x86DotnetRoot = GetX86DotnetRoot();
			if (x86DotnetRoot is not null)
			{
				startInfo.Environment["DOTNET_ROOT"] = x86DotnetRoot;
				startInfo.Environment["DOTNET_ROOT_X86"] = x86DotnetRoot;
				startInfo.Environment["DOTNET_ROOT(x86)"] = x86DotnetRoot;
			}
		}

		return startInfo;
	}

	private static string? GetX86DotnetRoot()
	{
		var root = Environment.GetEnvironmentVariable("DOTNET_ROOT_X86") ??
			Environment.GetEnvironmentVariable("DOTNET_ROOT(x86)") ??
			@"C:\Program Files (x86)\dotnet\";

		return Directory.Exists(root) ? root : null;
	}

	private string ExePath { get; set; } = string.Empty;
	private static string CurrentPlatform => Environment.Is64BitProcess ? "x64" : "x86";
}
