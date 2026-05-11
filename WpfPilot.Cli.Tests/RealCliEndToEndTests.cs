namespace WpfPilot.Cli.Tests;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using NUnit.Framework;
using WpfPilot.AppDriverPayload.Commands;
using WpfPilot.Cli.Connection;
using WpfPilot.Interop;

[TestFixture]
[NonParallelizable]
[Category("RealCli")]
public sealed class RealCliEndToEndTests
{
	[SetUp]
	public void StartApp()
	{
		CliPath = Path.Combine(AppContext.BaseDirectory, "WpfPilot.Cli.exe");
		Assert.True(File.Exists(CliPath), $"Could not find CLI executable at {CliPath}.");

		ExampleAppPath = ResolveExampleAppPath();
		if (ExampleAppPath is null)
			Assert.Ignore("Could not find WpfPilot.ExampleApp.exe. Build WpfPilot.ExampleApp for x86 Release net8.0-windows to run real CLI tests.");

		App = StartExampleApp(waitForMainWindow: true);
		PipeId = NewPipeId("real-cli", App!);
	}

	[TearDown]
	public void StopApp()
	{
		StopProcess(App);
	}

	[Test]
	public void HappyPathWorkflowAgainstExampleApp()
	{
		using (var processes = AssertSingleJson(RunCliWithoutTarget("processes", "--name", "WpfPilot.ExampleApp")))
		{
			var matches = processes.RootElement.GetProperty("data").GetProperty("processes").EnumerateArray();
			Assert.True(matches.Any(x => x.GetProperty("pid").GetInt32() == App!.Id));
		}

		using (var ping = AssertSingleJson(RunCli("ping")))
		{
			var target = ping.RootElement.GetProperty("target");
			Assert.AreEqual(App!.Id, target.GetProperty("pid").GetInt32());
			Assert.AreNotEqual("unknown", target.GetProperty("architecture").GetString());
			Assert.GreaterOrEqual(ping.RootElement.GetProperty("data").GetProperty("rootCount").GetInt32(), 1);
		}

		using (var tree = AssertSingleJson(RunCliNoInject("tree", "--max-depth", "8", "--limit", "250", "--props", "Name,Content,Text,IsVisible,IsEnabled")))
		{
			Assert.Greater(tree.RootElement.GetProperty("data").GetProperty("returnedCount").GetInt32(), 0);
		}

		var buttonId = FindTargetIdByName("HelloWorldButton");
		var textBoxId = FindTargetIdByName("TextBox1");

		using (var node = AssertSingleJson(RunCliNoInject("node", "--target-id", buttonId, "--ancestors", "--children")))
		{
			Assert.AreEqual(buttonId, node.RootElement.GetProperty("data").GetProperty("node").GetProperty("targetId").GetString());
			Assert.Greater(node.RootElement.GetProperty("data").GetProperty("ancestors").GetArrayLength(), 0);
		}

		using (var props = AssertSingleJson(RunCliNoInject("props", "--target-id", buttonId, "--props", "Name,Content,IsVisible")))
		{
			Assert.AreEqual("HelloWorldButton", props.RootElement.GetProperty("data").GetProperty("properties").GetProperty("Name").GetString());
		}

		using (var selectors = AssertSingleJson(RunCliNoInject("selectors", "--target-id", textBoxId)))
		{
			Assert.Greater(selectors.RootElement.GetProperty("data").GetProperty("suggestions").GetArrayLength(), 0);
		}

		using (var screenshot = AssertSingleJson(RunCliNoInject("screenshot", "--target-id", buttonId, "--image-format", "png", "--base64")))
		{
			var data = screenshot.RootElement.GetProperty("data");
			Assert.AreEqual(buttonId, data.GetProperty("targetId").GetString());
			Assert.AreEqual("png", data.GetProperty("format").GetString());
			Assert.Greater(data.GetProperty("byteCount").GetInt32(), 0);
			Assert.Greater(data.GetProperty("width").GetInt32(), 0);
			Assert.Greater(data.GetProperty("height").GetInt32(), 0);
			Assert.IsNotEmpty(data.GetProperty("base64").GetString());
		}

		using (var wait = AssertSingleJson(RunCliNoInject("wait", "--name", "HelloWorldButton", "--interval-ms", "50")))
		{
			var data = wait.RootElement.GetProperty("data");
			Assert.True(data.GetProperty("matched").GetBoolean());
			Assert.GreaterOrEqual(data.GetProperty("matchCount").GetInt32(), 1);
		}

		AssertPipeIdle(minimumCommandsHandled: 10);
		AssertTargetSurvived();
	}

	[Test]
	public void PingCanAttachWhileExampleAppSplashScreenIsShowing()
	{
		StopProcess(App);
		App = StartExampleApp(waitForMainWindow: false, "--splash-screen", "--splash-screen-delay-ms", "5000");
		PipeId = NewPipeId("real-cli-splash", App!);

		using (var ping = AssertSingleJson(RunCli("ping", "--timeout-ms", "5000")))
		{
			var target = ping.RootElement.GetProperty("target");
			Assert.AreEqual(App!.Id, target.GetProperty("pid").GetInt32());
		}

		using (var wait = AssertSingleJson(RunCliNoInject("wait", "--name", "HelloWorldButton", "--visible", "--interval-ms", "100", "--timeout-ms", "10000")))
			AssertWaitMatched(wait);

		AssertTargetSurvived();
	}

	[Test]
	public void ActionWorkflowAndAllowedOperationsAgainstExampleApp()
	{
		PrimePipe();

		using (var click = AssertSingleJson(RunCliNoInject("click", "--name", "HelloWorldButton", "--after", "none")))
		{
			AssertActionResult(click, "click", "HelloWorldButton", "none");
			Assert.False(click.RootElement.GetProperty("data").TryGetProperty("afterSnapshot", out _));
		}

		using (var focus = AssertSingleJson(RunCliNoInject("focus", "--name", "TextBox1", "--after", "target")))
		{
			AssertActionResult(focus, "focus", "TextBox1", "target");
			Assert.AreEqual("TextBox1", focus.RootElement.GetProperty("data").GetProperty("afterSnapshot").GetProperty("node").GetProperty("properties").GetProperty("Name").GetString());
		}

		using (var type = AssertSingleJson(RunCliNoInject("type", "--name", "TextBox1", "--text", "t", "--clear-first", "--after", "target")))
		{
			AssertActionResult(type, "type", "TextBox1", "target");
			Assert.AreEqual("TextBox1", type.RootElement.GetProperty("data").GetProperty("afterSnapshot").GetProperty("node").GetProperty("properties").GetProperty("Name").GetString());
		}

		using (var key = AssertSingleJson(RunCliNoInject("key", "--keys", "LeftCtrl+A", "--delay-ms", "0")))
		{
			Assert.AreEqual("key", key.RootElement.GetProperty("data").GetProperty("action").GetString());
		}

		using (var set = AssertSingleJson(RunCliNoInject("set", "--name", "TextBox1", "--property", "Text", "--value", "\"set from real cli\"", "--after", "target")))
		{
			AssertActionResult(set, "set", "TextBox1", "target");
			Assert.AreEqual("set from real cli", set.RootElement.GetProperty("data").GetProperty("afterSnapshot").GetProperty("node").GetProperty("properties").GetProperty("Text").GetString());
		}

		AssertActionResult(AssertSingleJson(RunCliNoInject("raise", "--name", "HelloWorldButton", "--event", "Click")), "raise", "HelloWorldButton", "none");
		AssertActionResult(AssertSingleJson(RunCliNoInject("raise", "--name", "HelloWorldButton", "--event", "MouseDoubleClick")), "raise", "HelloWorldButton", "none");
		AssertActionResult(AssertSingleJson(RunCliNoInject("invoke", "--name", "TextBox1", "--operation", "BringIntoView")), "invoke", "TextBox1", "none");
		AssertActionResult(AssertSingleJson(RunCliNoInject("invoke", "--name", "TextBox1", "--operation", "Focus")), "invoke", "TextBox1", "none");
		AssertActionResult(AssertSingleJson(RunCliNoInject("invoke", "--name", "ListBoxItem1", "--operation", "Select")), "invoke", "ListBoxItem1", "none");
		AssertActionResult(AssertSingleJson(RunCliNoInject("invoke", "--name", "ExpanderControl", "--operation", "Expand", "--after", "tree")), "invoke", "ExpanderControl", "tree");
		AssertActionResult(AssertSingleJson(RunCliNoInject("invoke", "--name", "ExpanderControl", "--operation", "Collapse")), "invoke", "ExpanderControl", "none");
		AssertActionResult(AssertSingleJson(RunCliNoInject("invoke", "--type", "CheckBox", "--first", "--operation", "Uncheck")), "invoke", null, "none");
		AssertActionResult(AssertSingleJson(RunCliNoInject("invoke", "--type", "CheckBox", "--first", "--operation", "Check")), "invoke", null, "none");

		AssertPipeIdle(minimumCommandsHandled: 20);
		AssertTargetSurvived();
	}

	[Test]
	public void WinFormsNativeAndSystemDialogWorkflowAgainstExampleApp()
	{
		PrimePipe();

		AssertActionResult(
			AssertSingleJson(RunCliNoInject("click", "--name", "HostedWinFormsButton", "--after", "none")),
			"click",
			"HostedWinFormsButton",
			"none");
		using (var hostedStatus = AssertSingleJson(RunCliNoInject("wait", "--name", "EventDisplay", "--prop", "Text=HostedWinFormsButton_Click event triggered.", "--interval-ms", "50")))
			AssertWaitMatched(hostedStatus);

		AssertActionResult(
			AssertSingleJson(RunCliNoInject("click", "--name", "OpenMessageBoxButton", "--after", "none")),
			"click",
			"OpenMessageBoxButton",
			"none");

		var messageBoxId = FindSingleTargetId("--type", "Dialog", "--prop", "Text=A caption.");
		Assert.That(messageBoxId, Does.StartWith("hwnd-"));
		using (var messageBoxScreenshot = AssertSingleJson(RunCliNoInject("screenshot", "--target-id", messageBoxId, "--image-format", "png", "--base64")))
			AssertScreenshotData(messageBoxScreenshot, "png", messageBoxId);

		AssertActionResult(
			AssertSingleJson(RunCliNoInject("click", "--type", "Button", "--contains", "Text=Yes", "--first", "--after", "none")),
			"click",
			null,
			"none");
		using (var choseYes = AssertSingleJson(RunCliNoInject("wait", "--name", "EventDisplay", "--prop", "Text=Chose Yes.", "--interval-ms", "50")))
			AssertWaitMatched(choseYes);

		var filePath = Path.GetTempFileName();
		try
		{
			AssertActionResult(
				AssertSingleJson(RunCliNoInject("click", "--name", "OpenFileDialogButton", "--after", "none")),
				"click",
				"OpenFileDialogButton",
				"none");

			var dialogId = WaitSingleTargetId("--type", "Dialog", "--contains", "Text=WpfPilot Open File");
			Assert.That(dialogId, Does.StartWith("hwnd-"));

			AssertActionResult(
				AssertSingleJson(RunCliNoInject("set", "--target-id", dialogId, "--property", "FileName", "--value", filePath, "--after", "none")),
				"set",
				null,
				"none");
			AssertActionResult(
				AssertSingleJson(RunCliNoInject("invoke", "--target-id", dialogId, "--operation", "AcceptDialog", "--after", "none")),
				"invoke",
				null,
				"none");

			using (var opened = AssertSingleJson(RunCliNoInject("wait", "--name", "EventDisplay", "--prop", $"Text=Opened file: {Path.GetFileName(filePath)}", "--interval-ms", "50")))
				AssertWaitMatched(opened);

			AssertActionResult(
				AssertSingleJson(RunCliNoInject("click", "--name", "OpenFileDialogButton", "--after", "none")),
				"click",
				"OpenFileDialogButton",
				"none");
			var cancelDialogId = WaitSingleTargetId("--type", "Dialog", "--contains", "Text=WpfPilot Open File");
			AssertActionResult(
				AssertSingleJson(RunCliNoInject("invoke", "--target-id", cancelDialogId, "--operation", "CancelDialog", "--after", "none")),
				"invoke",
				null,
				"none");

			using var canceled = AssertSingleJson(RunCliNoInject("wait", "--name", "EventDisplay", "--prop", "Text=Open file dialog canceled.", "--interval-ms", "50"));
			AssertWaitMatched(canceled);
		}
		finally
		{
			File.Delete(filePath);
		}

		AssertPipeIdle(minimumCommandsHandled: 15);
		AssertTargetSurvived();
	}

	[Test]
	public void PureWinFormsAndWinFormsSystemDialogWorkflowAgainstWinFormsExampleApp()
	{
		StopProcess(App);
		App = null;

		ExampleAppPath = ResolveWinFormsExampleAppPath();
		if (ExampleAppPath is null)
			Assert.Ignore("Could not find WpfPilot.WinFormsExampleApp.exe. Build WpfPilot.WinFormsExampleApp for x64 Debug net8.0-windows to run real CLI WinForms tests.");

		App = StartExampleApp(waitForMainWindow: true);
		PipeId = NewPipeId("real-cli-winforms", App);
		PrimePipe();

		using (var tree = AssertSingleJson(RunCliNoInject("tree", "--max-depth", "8", "--limit", "250", "--props", "Name,Text,IsVisible,IsEnabled", "--type-names", "Form,Button,TextBox,CheckBox,Label")))
			Assert.Greater(tree.RootElement.GetProperty("data").GetProperty("returnedCount").GetInt32(), 0);

		AssertActionResult(
			AssertSingleJson(RunCliNoInject("click", "--name", "SubmitButton", "--after", "none")),
			"click",
			"SubmitButton",
			"none");
		using (var submitted = AssertSingleJson(RunCliNoInject("wait", "--name", "StatusLabel", "--prop", "Text=SubmitButton_Click event triggered.", "--interval-ms", "50")))
			AssertWaitMatched(submitted);

		AssertActionResult(
			AssertSingleJson(RunCliNoInject("type", "--name", "InputTextBox", "--text", "cli winforms", "--clear-first", "--after", "target")),
			"type",
			"InputTextBox",
			"target");
		using (var typed = AssertSingleJson(RunCliNoInject("wait", "--name", "StatusLabel", "--prop", "Text=InputTextBox_TextChanged: cli winforms", "--interval-ms", "50")))
			AssertWaitMatched(typed);

		AssertActionResult(
			AssertSingleJson(RunCliNoInject("invoke", "--name", "AgreeCheckBox", "--operation", "Check", "--after", "none")),
			"invoke",
			"AgreeCheckBox",
			"none");
		using (var checkedStatus = AssertSingleJson(RunCliNoInject("wait", "--name", "StatusLabel", "--prop", "Text=AgreeCheckBox_CheckedChanged: checked", "--interval-ms", "50")))
			AssertWaitMatched(checkedStatus);

		var submitButtonId = FindTargetIdByName("SubmitButton");
		using (var submitScreenshot = AssertSingleJson(RunCliNoInject("screenshot", "--target-id", submitButtonId, "--image-format", "png", "--base64")))
			AssertScreenshotData(submitScreenshot, "png", submitButtonId);

		AssertActionResult(
			AssertSingleJson(RunCliNoInject("click", "--name", "OpenModalDialogButton", "--after", "none")),
			"click",
			"OpenModalDialogButton",
			"none");
		using (var modal = AssertSingleJson(RunCliNoInject("wait", "--name", "ModalDialogForm", "--interval-ms", "50")))
			AssertWaitMatched(modal);
		AssertActionResult(
			AssertSingleJson(RunCliNoInject("type", "--name", "ModalInputTextBox", "--text", "cli modal", "--clear-first", "--after", "none")),
			"type",
			"ModalInputTextBox",
			"none");
		AssertActionResult(
			AssertSingleJson(RunCliNoInject("click", "--name", "ModalOkButton", "--after", "none")),
			"click",
			"ModalOkButton",
			"none");
		using (var modalAccepted = AssertSingleJson(RunCliNoInject("wait", "--name", "StatusLabel", "--prop", "Text=ModalDialog accepted: cli modal", "--interval-ms", "50")))
			AssertWaitMatched(modalAccepted);

		var filePath = Path.GetTempFileName();
		try
		{
			AssertActionResult(
				AssertSingleJson(RunCliNoInject("click", "--name", "OpenFileDialogButton", "--after", "none")),
				"click",
				"OpenFileDialogButton",
				"none");

			var dialogId = WaitSingleTargetId("--type", "Dialog", "--contains", "Text=WpfPilot WinForms Open File");
			Assert.That(dialogId, Does.StartWith("hwnd-"));
			AssertActionResult(
				AssertSingleJson(RunCliNoInject("set", "--target-id", dialogId, "--property", "FileName", "--value", filePath, "--after", "none")),
				"set",
				null,
				"none");
			AssertActionResult(
				AssertSingleJson(RunCliNoInject("invoke", "--target-id", dialogId, "--operation", "AcceptDialog", "--after", "none")),
				"invoke",
				null,
				"none");
			using (var opened = AssertSingleJson(RunCliNoInject("wait", "--name", "StatusLabel", "--prop", $"Text=Opened file: {Path.GetFileName(filePath)}", "--interval-ms", "50")))
				AssertWaitMatched(opened);

			AssertActionResult(
				AssertSingleJson(RunCliNoInject("click", "--name", "OpenFileDialogButton", "--after", "none")),
				"click",
				"OpenFileDialogButton",
				"none");
			var cancelDialogId = WaitSingleTargetId("--type", "Dialog", "--contains", "Text=WpfPilot WinForms Open File");
			AssertActionResult(
				AssertSingleJson(RunCliNoInject("invoke", "--target-id", cancelDialogId, "--operation", "CancelDialog", "--after", "none")),
				"invoke",
				null,
				"none");
			using var canceled = AssertSingleJson(RunCliNoInject("wait", "--name", "StatusLabel", "--prop", "Text=Open file dialog canceled.", "--interval-ms", "50"));
			AssertWaitMatched(canceled);
		}
		finally
		{
			File.Delete(filePath);
		}

		AssertPipeIdle(minimumCommandsHandled: 20);
		AssertTargetSurvived();
	}

	[Test]
	public void ScreenshotScenariosAgainstExampleApp()
	{
		PrimePipe();
		var buttonId = FindTargetIdByName("HelloWorldButton");

		using (var base64 = AssertSingleJson(RunCliNoInject("screenshot", "--image-format", "png", "--base64")))
		{
			var data = base64.RootElement.GetProperty("data");
			Assert.AreEqual("png", data.GetProperty("format").GetString());
			Assert.Greater(data.GetProperty("byteCount").GetInt32(), 0);
			Assert.Greater(data.GetProperty("width").GetInt32(), 0);
			Assert.Greater(data.GetProperty("height").GetInt32(), 0);
			Assert.IsNotEmpty(data.GetProperty("base64").GetString());
		}

		var outputPath = Path.Combine(TestContext.CurrentContext.WorkDirectory, $"real-cli-{Guid.NewGuid():N}.png");
		using (var file = AssertSingleJson(RunCliNoInject("screenshot", "--image-format", "png", "--out", outputPath)))
		{
			var data = file.RootElement.GetProperty("data");
			Assert.AreEqual(Path.GetFullPath(outputPath), data.GetProperty("path").GetString());
			Assert.True(File.Exists(outputPath));
			Assert.AreEqual(data.GetProperty("byteCount").GetInt32(), new FileInfo(outputPath).Length);
			Assert.False(data.TryGetProperty("base64", out _));
		}

		using (var element = AssertSingleJson(RunCliNoInject("screenshot", "--target-id", buttonId, "--image-format", "png", "--base64")))
		{
			var data = element.RootElement.GetProperty("data");
			Assert.AreEqual(buttonId, data.GetProperty("targetId").GetString());
			Assert.Greater(data.GetProperty("byteCount").GetInt32(), 0);
		}

		AssertError(RunCliNoInject("screenshot", "--target-id", Guid.NewGuid().ToString(), "--image-format", "png"), "stale-target", 8);

		var invalidOutputPath = Path.Combine(TestContext.CurrentContext.WorkDirectory, $"real-cli-invalid-{Guid.NewGuid():N}");
		Directory.CreateDirectory(invalidOutputPath);
		AssertError(RunCliNoInject("screenshot", "--out", invalidOutputPath), "invalid-arguments", 1);

		AssertPipeIdle(minimumCommandsHandled: 8);
	}

	[Test]
	public void StreamEnvelopesAgainstExampleApp()
	{
		PrimePipe();

		foreach (var streamKind in new[] { "visual-tree", "visual-tree-delta", "screenshot", "event-log" })
		{
			var result = RunCliNoInject("stream", streamKind, "--duration-ms", "900", "--interval-ms", "150");
			Assert.AreEqual(0, result.ExitCode, result.ToString());
			var lines = result.StdoutLines;
			Assert.GreaterOrEqual(lines.Count, 3, result.ToString());

			using var started = JsonDocument.Parse(lines[0]);
			Assert.True(started.RootElement.GetProperty("ok").GetBoolean(), result.ToString());
			Assert.AreEqual($"stream {streamKind}", started.RootElement.GetProperty("command").GetString());
			var data = started.RootElement.GetProperty("data");
			var subscriptionId = data.GetProperty("subscriptionId").GetString();
			Assert.IsNotEmpty(subscriptionId);
			Assert.AreEqual(streamKind, data.GetProperty("streamKind").GetString());
			Assert.AreEqual("started", data.GetProperty("status").GetString());

			using var message = JsonDocument.Parse(FindFirstStreamMessageLine(lines, result));
			AssertStreamMessage(streamKind, subscriptionId!, message.RootElement);

			if (streamKind == "visual-tree-delta")
			{
				using var deltaMessage = JsonDocument.Parse(FindFirstDeltaStreamMessageLine(lines, result));
				AssertDeltaStreamMessage(subscriptionId!, deltaMessage.RootElement);
			}

			using var stopped = JsonDocument.Parse(lines[^1]);
			Assert.True(stopped.RootElement.GetProperty("ok").GetBoolean(), result.ToString());
			Assert.AreEqual(subscriptionId, stopped.RootElement.GetProperty("data").GetProperty("subscriptionId").GetString());
			Assert.AreEqual("stopped", stopped.RootElement.GetProperty("data").GetProperty("status").GetString());

			AssertPipeEventuallyIdle();
		}
	}

	[Test]
	public void StreamClientDisconnectLeavesPipeIdleAgainstExampleApp()
	{
		PrimePipe();

		var canceled = RunCliAndKillAfter(750, "stream", "event-log", "--duration-ms", "0", "--interval-ms", "100");

		Assert.AreNotEqual(0, canceled.ExitCode, canceled.ToString());
		AssertPipeEventuallyIdle();
		AssertTargetSurvived();
	}

	[Test]
	public void WaitScenariosAgainstExampleApp()
	{
		PrimePipe();

		using (var immediate = AssertSingleJson(RunCliNoInject("wait", "--name", "HelloWorldButton", "--visible", "--interval-ms", "50", "--timeout-ms", "1000")))
		{
			AssertWaitMatched(immediate);
			Assert.AreEqual(1, immediate.RootElement.GetProperty("data").GetProperty("attempts").GetInt32());
		}

		using (var disabledExists = AssertSingleJson(RunCliNoInject("wait", "--name", "DisabledWaitButton", "--interval-ms", "50", "--timeout-ms", "1000")))
			AssertWaitMatched(disabledExists);

		AssertError(
			RunCliNoInject("wait", "--name", "DisabledWaitButton", "--enabled", "--require-match", "--interval-ms", "50", "--timeout-ms", "300"),
			"no-match",
			8);

		using (var timeoutWithoutRequireMatch = AssertSingleJson(RunCliNoInject("wait", "--name", "DefinitelyMissing", "--interval-ms", "50", "--timeout-ms", "300")))
		{
			var data = timeoutWithoutRequireMatch.RootElement.GetProperty("data");
			Assert.False(data.GetProperty("matched").GetBoolean());
			Assert.AreEqual(0, data.GetProperty("matchCount").GetInt32());
		}

		AssertError(
			RunCliNoInject("wait", "--name", "DefinitelyMissing", "--require-match", "--interval-ms", "50", "--timeout-ms", "300"),
			"no-match",
			8);

		AssertActionResult(AssertSingleJson(RunCliNoInject("click", "--name", "DelayedRevealButton")), "click", "DelayedRevealButton", "none");
		using (var delayed = AssertSingleJson(RunCliNoInject("wait", "--name", "DelayedReadyText", "--visible", "--interval-ms", "100", "--timeout-ms", "6000")))
		{
			AssertWaitMatched(delayed);
			Assert.Greater(delayed.RootElement.GetProperty("data").GetProperty("attempts").GetInt32(), 1);
		}

		var canceled = RunCliAndKillAfter(750, "wait", "--name", "DefinitelyMissingForCancellation", "--interval-ms", "100", "--timeout-ms", "10000");
		Assert.AreNotEqual(0, canceled.ExitCode, canceled.ToString());
		AssertPipeEventuallyIdle();
		AssertTargetSurvived();
	}

	[Test]
	public void RealCliFailuresReturnStableJson()
	{
		PrimePipe();

		AssertError(RunCliWithoutTarget("ping", "--pid", "2147483647", "--timeout-ms", "500"), "target-not-found", 2);
		AssertError(RunCliNoInject("find", "--name", "DefinitelyMissing", "--require-match"), "no-match", 8);
		AssertError(RunCli("screenshot", "--image-format", "tiff"), "invalid-arguments", 1);
		AssertError(RunCliNoInject("raise", "--name", "HelloWorldButton", "--event", "Loaded"), "protocol-error", 5);
		AssertError(RunCliNoInject("invoke", "--name", "TextBox1", "--operation", "Delete"), "protocol-error", 5);
		AssertError(RunCliNoInject("key", "--keys", "DefinitelyNotAKey"), "protocol-error", 5);

		Process? secondApp = null;
		try
		{
			secondApp = Process.Start(new ProcessStartInfo(ExampleAppPath!)
			{
				WorkingDirectory = Path.GetDirectoryName(ExampleAppPath!)!,
				UseShellExecute = true,
			});
			Assert.IsNotNull(secondApp);
			WaitForMainWindow(secondApp!);

			AssertError(
				RunCliWithoutTarget("ping", "--process", "WpfPilot.ExampleApp", "--pipe-id", PipeId, "--timeout-ms", "500"),
				"ambiguous-target",
				2);
		}
		finally
		{
			StopProcess(secondApp);
		}
	}

	[Test]
	public void RealCliStreamCommandTimeoutReturnsStableJson()
	{
		var pipeId = $"timeout-{Environment.ProcessId}-{Guid.NewGuid():N}";
		var pipeName = CliPipeName.ForProcess(Environment.ProcessId, pipeId);
		using var server = new ReusableNamedPipeServer(pipeName);
		var serverTask = Task.Run(() => ServeHelloAndSilentStream(server, pipeName));

		var result = RunCliCore(
			includeTarget: false,
			noInject: false,
			new[]
			{
				"stream",
				"event-log",
				"--pid",
				Environment.ProcessId.ToString(),
				"--pipe-id",
				pipeId,
				"--timeout-ms",
				"50",
				"--interval-ms",
				"50",
				"--no-inject",
			});

		Assert.AreEqual(6, result.ExitCode, result.ToString());
		Assert.GreaterOrEqual(result.StdoutLines.Count, 2, result.ToString());
		foreach (var line in result.StdoutLines)
		{
			using var json = JsonDocument.Parse(line);
			Assert.True(json.RootElement.TryGetProperty("ok", out _), line);
		}

		using var last = JsonDocument.Parse(result.StdoutLines.Last());
		Assert.False(last.RootElement.GetProperty("ok").GetBoolean(), result.ToString());
		Assert.AreEqual("command-timeout", last.RootElement.GetProperty("error").GetProperty("code").GetString());
		Assert.True(serverTask.Wait(5_000), "Fake stream server did not observe the CLI disconnect.");
		serverTask.GetAwaiter().GetResult();
	}

	[Test]
	public void RealCliReportsTargetExitedWhenProcessDiesBetweenAttachAndCommand()
	{
		var targetProcess = StartSleepProcess();
		try
		{
			var pipeId = $"target-exited-{targetProcess.Id}-{Guid.NewGuid():N}";
			var pipeName = CliPipeName.ForProcess(targetProcess.Id, pipeId);
			using var server = new ReusableNamedPipeServer(pipeName);
			var serverTask = Task.Run(() => ServeHelloKillTargetAndExpectDisconnect(server, pipeName, targetProcess));

			var result = RunCliCore(
				includeTarget: false,
				noInject: false,
				new[]
				{
					"ping",
					"--pid",
					targetProcess.Id.ToString(),
					"--pipe-id",
					pipeId,
					"--timeout-ms",
					"1000",
					"--no-inject",
				});

			AssertError(result, "target-exited", 7);
			Assert.True(serverTask.Wait(5_000), "Fake pipe server did not observe the CLI disconnect.");
			serverTask.GetAwaiter().GetResult();
		}
		finally
		{
			StopProcess(targetProcess);
		}
	}

	[Test]
	public void NoInjectFailsCleanlyWhenReusablePipeIsInactive()
	{
		var inactivePipeId = $"inactive-{App!.Id}-{Guid.NewGuid():N}";

		AssertError(
			RunCliCore(
				includeTarget: false,
				noInject: false,
				new[]
				{
					"ping",
					"--pid",
					App.Id.ToString(),
					"--pipe-id",
					inactivePipeId,
					"--timeout-ms",
					"500",
					"--no-inject",
				}),
			"pipe-failed",
			5);

		AssertTargetSurvived();
	}

	[Test]
	public void StaleTargetIdsFailForEveryTargetBasedAction()
	{
		PrimePipe();
		var staleTargetId = Guid.NewGuid().ToString();
		var cases = new[]
		{
			new[] { "click", "--target-id", staleTargetId },
			new[] { "focus", "--target-id", staleTargetId },
			new[] { "type", "--target-id", staleTargetId, "--text", "ignored" },
			new[] { "set", "--target-id", staleTargetId, "--property", "Text", "--value", "ignored" },
			new[] { "raise", "--target-id", staleTargetId, "--event", "Click" },
			new[] { "invoke", "--target-id", staleTargetId, "--operation", "Focus" },
		};

		foreach (var command in cases)
			AssertError(RunCliNoInject(command), "stale-target", 8);
	}

	[Test]
	public void SelectorBasedActionsCoverResolutionModes()
	{
		PrimePipe();

		AssertActionResult(
			AssertSingleJson(RunCliNoInject("click", "--type", "Button", "--contains", "Content=Click", "--require-visible", "--require-enabled", "--first")),
			"click",
			"HelloWorldButton",
			"none");
		AssertActionResult(
			AssertSingleJson(RunCliNoInject("focus", "--type", "TextBox", "--index", "1", "--require-visible", "--require-enabled")),
			"focus",
			"TextBox1",
			"none");
		AssertActionResult(
			AssertSingleJson(RunCliNoInject("set", "--regex", "Name=^TextBox1$", "--property", "Text", "--value", "\"selector set\"")),
			"set",
			"TextBox1",
			"none");

		AssertError(RunCliNoInject("click", "--type", "Button"), "ambiguous-target", 2);
		AssertError(RunCliNoInject("focus", "--name", "DefinitelyMissing"), "no-match", 8);
	}

	private void PrimePipe()
	{
		using var ping = AssertSingleJson(RunCli("ping"));
		Assert.True(ping.RootElement.GetProperty("ok").GetBoolean());
	}

	private string FindTargetIdByName(string name)
	{
		using var result = AssertSingleJson(RunCliNoInject("find", "--name", name, "--limit", "1"));
		var matches = result.RootElement.GetProperty("data").GetProperty("matches").EnumerateArray().ToArray();
		Assert.AreEqual(1, matches.Length, $"Expected exactly one match for {name}.");
		return matches[0].GetProperty("targetId").GetString()!;
	}

	private string FindSingleTargetId(params string[] findArgs)
	{
		var args = new List<string> { "find" };
		args.AddRange(findArgs);
		args.Add("--limit");
		args.Add("1");
		args.Add("--require-match");

		using var result = AssertSingleJson(RunCliNoInject(args.ToArray()));
		var matches = result.RootElement.GetProperty("data").GetProperty("matches").EnumerateArray().ToArray();
		Assert.AreEqual(1, matches.Length, $"Expected exactly one match for `{string.Join(" ", findArgs)}`.");
		return matches[0].GetProperty("targetId").GetString()!;
	}

	private string WaitSingleTargetId(params string[] waitArgs)
	{
		var args = new List<string> { "wait" };
		args.AddRange(waitArgs);
		args.Add("--interval-ms");
		args.Add("50");
		args.Add("--require-match");

		using var result = AssertSingleJson(RunCliNoInject(args.ToArray()));
		AssertWaitMatched(result);
		var matches = result.RootElement.GetProperty("data").GetProperty("matches").EnumerateArray().ToArray();
		Assert.AreEqual(1, matches.Length, $"Expected exactly one match for `{string.Join(" ", waitArgs)}`.");
		return matches[0].GetProperty("targetId").GetString()!;
	}

	private void AssertPipeIdle(int minimumCommandsHandled)
	{
		using var status = AssertSingleJson(RunCliNoInject("pipe", "status"));
		var data = status.RootElement.GetProperty("data");
		StringAssert.Contains(PipeId, data.GetProperty("pipeName").GetString());
		Assert.False(data.GetProperty("isBusy").GetBoolean());
		Assert.False(data.GetProperty("isSending").GetBoolean());
		Assert.AreEqual(0, GetArrayLengthOrZero(data, "activeSubscriptions"));
		Assert.AreEqual("waiting-for-client-or-command", data.GetProperty("idleMode").GetString());
		Assert.GreaterOrEqual(data.GetProperty("totalCommandsHandled").GetInt32(), minimumCommandsHandled);
	}

	private void AssertTargetSurvived()
	{
		App!.Refresh();
		Assert.False(App.HasExited);
	}

	private static void AssertActionResult(JsonDocument json, string action, string? expectedName, string after)
	{
		var data = json.RootElement.GetProperty("data");
		Assert.AreEqual(action, data.GetProperty("action").GetString());
		Assert.AreEqual(after, data.GetProperty("after").GetString());
		if (expectedName is not null)
			Assert.AreEqual(expectedName, data.GetProperty("resolvedTarget").GetProperty("properties").GetProperty("Name").GetString());
	}

	private static void AssertScreenshotData(JsonDocument json, string expectedFormat, string? expectedTargetId = null)
	{
		var data = json.RootElement.GetProperty("data");
		Assert.AreEqual(expectedFormat, data.GetProperty("format").GetString());
		if (expectedTargetId is not null)
			Assert.AreEqual(expectedTargetId, data.GetProperty("targetId").GetString());
		Assert.Greater(data.GetProperty("byteCount").GetInt32(), 0);
		Assert.Greater(data.GetProperty("width").GetInt32(), 0);
		Assert.Greater(data.GetProperty("height").GetInt32(), 0);
		Assert.IsNotEmpty(data.GetProperty("base64").GetString());
	}

	private static void AssertWaitMatched(JsonDocument json)
	{
		var data = json.RootElement.GetProperty("data");
		Assert.True(data.GetProperty("matched").GetBoolean());
		Assert.GreaterOrEqual(data.GetProperty("matchCount").GetInt32(), 1);
		Assert.GreaterOrEqual(data.GetProperty("matches").GetArrayLength(), 1);
	}

	private static string FindFirstStreamMessageLine(IReadOnlyList<string> lines, CliRunResult result)
	{
		foreach (var line in lines.Skip(1))
		{
			using var json = JsonDocument.Parse(line);
			if (json.RootElement.GetProperty("data").TryGetProperty("message", out _))
				return line;
		}

		Assert.Fail($"No stream message envelope was written.{Environment.NewLine}{result}");
		return string.Empty;
	}

	private static string FindFirstDeltaStreamMessageLine(IReadOnlyList<string> lines, CliRunResult result)
	{
		foreach (var line in lines.Skip(1))
		{
			using var json = JsonDocument.Parse(line);
			if (!json.RootElement.GetProperty("data").TryGetProperty("message", out var message))
				continue;

			var payload = message.GetProperty("data");
			if (payload.TryGetProperty("isDelta", out var isDelta) && isDelta.GetBoolean())
				return line;
		}

		Assert.Fail($"No visual-tree-delta message was written.{Environment.NewLine}{result}");
		return string.Empty;
	}

	private static void AssertStreamMessage(string streamKind, string subscriptionId, JsonElement root)
	{
		Assert.True(root.GetProperty("ok").GetBoolean());
		Assert.AreEqual($"stream {streamKind}", root.GetProperty("command").GetString());

		var data = root.GetProperty("data");
		Assert.AreEqual(streamKind, data.GetProperty("streamKind").GetString());
		var message = data.GetProperty("message");
		Assert.AreEqual(subscriptionId, message.GetProperty("subscriptionId").GetString());
		Assert.AreEqual(streamKind, message.GetProperty("kind").GetString());
		Assert.GreaterOrEqual(message.GetProperty("sequence").GetInt64(), 1);

		var payload = message.GetProperty("data");
		switch (streamKind)
		{
			case "visual-tree":
			case "visual-tree-delta":
				Assert.False(payload.GetProperty("isDelta").GetBoolean());
				Assert.Greater(payload.GetProperty("snapshot").GetProperty("nodes").GetArrayLength(), 0);
				Assert.False(payload.GetProperty("snapshot").TryGetProperty("rootIds", out _));
				break;
			case "screenshot":
				Assert.AreEqual("png", payload.GetProperty("format").GetString());
				Assert.Greater(payload.GetProperty("byteCount").GetInt32(), 0);
				Assert.IsNotEmpty(payload.GetProperty("base64Screenshot").GetString());
				break;
			case "event-log":
				Assert.AreEqual("heartbeat", payload.GetProperty("eventKind").GetString());
				break;
			default:
				Assert.Fail($"Unhandled stream kind: {streamKind}");
				break;
		}
	}

	private static void AssertDeltaStreamMessage(string subscriptionId, JsonElement root)
	{
		Assert.True(root.GetProperty("ok").GetBoolean());
		Assert.AreEqual("stream visual-tree-delta", root.GetProperty("command").GetString());

		var data = root.GetProperty("data");
		Assert.AreEqual("visual-tree-delta", data.GetProperty("streamKind").GetString());
		var message = data.GetProperty("message");
		Assert.AreEqual(subscriptionId, message.GetProperty("subscriptionId").GetString());
		Assert.AreEqual("visual-tree-delta", message.GetProperty("kind").GetString());
		Assert.GreaterOrEqual(message.GetProperty("sequence").GetInt64(), 2);

		var payload = message.GetProperty("data");
		Assert.True(payload.GetProperty("isDelta").GetBoolean());
		Assert.True(payload.TryGetProperty("hasChanges", out _));
		var metadata = payload.GetProperty("metadata");
		Assert.GreaterOrEqual(metadata.GetProperty("addedCount").GetInt32(), 0);
		Assert.GreaterOrEqual(metadata.GetProperty("changedCount").GetInt32(), 0);
		Assert.GreaterOrEqual(metadata.GetProperty("removedCount").GetInt32(), 0);
	}

	private static JsonDocument AssertSingleJson(CliRunResult result)
	{
		Assert.AreEqual(0, result.ExitCode, result.ToString());
		Assert.AreEqual(1, result.StdoutLines.Count, result.ToString());
		Assert.AreEqual(string.Empty, result.Stderr, result.ToString());
		var json = JsonDocument.Parse(result.StdoutLines[0]);
		Assert.True(json.RootElement.GetProperty("ok").GetBoolean(), result.ToString());
		return json;
	}

	private static void AssertError(CliRunResult result, string code, int exitCode)
	{
		Assert.AreEqual(exitCode, result.ExitCode, result.ToString());
		Assert.AreEqual(1, result.StdoutLines.Count, result.ToString());
		var json = JsonDocument.Parse(result.StdoutLines[0]);
		using (json)
		{
			Assert.False(json.RootElement.GetProperty("ok").GetBoolean(), result.ToString());
			Assert.AreEqual(code, json.RootElement.GetProperty("error").GetProperty("code").GetString());
		}
	}

	private CliRunResult RunCli(params string[] args)
	{
		return RunCliCore(includeTarget: true, noInject: false, args);
	}

	private CliRunResult RunCliNoInject(params string[] args)
	{
		return RunCliCore(includeTarget: true, noInject: true, args);
	}

	private CliRunResult RunCliWithoutTarget(params string[] args)
	{
		return RunCliCore(includeTarget: false, noInject: false, args);
	}

	private CliRunResult RunCliCore(bool includeTarget, bool noInject, IReadOnlyList<string> args)
	{
		var processStartInfo = new ProcessStartInfo(CliPath!)
		{
			UseShellExecute = false,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
		};

		foreach (var arg in args)
			processStartInfo.ArgumentList.Add(arg);

		if (includeTarget)
		{
			if (!ContainsOption(args, "--pid"))
			{
				processStartInfo.ArgumentList.Add("--pid");
				processStartInfo.ArgumentList.Add(App!.Id.ToString());
			}

			if (!ContainsOption(args, "--pipe-id"))
			{
				processStartInfo.ArgumentList.Add("--pipe-id");
				processStartInfo.ArgumentList.Add(PipeId!);
			}

			if (!ContainsOption(args, "--timeout-ms"))
			{
				processStartInfo.ArgumentList.Add("--timeout-ms");
				processStartInfo.ArgumentList.Add("5000");
			}
		}

		if (noInject)
			processStartInfo.ArgumentList.Add("--no-inject");

		using var process = Process.Start(processStartInfo);
		Assert.IsNotNull(process);
		var stdoutTask = process!.StandardOutput.ReadToEndAsync();
		var stderrTask = process.StandardError.ReadToEndAsync();
		if (!process.WaitForExit(30_000))
		{
			process.Kill(entireProcessTree: true);
			process.WaitForExit();
			Assert.Fail($"CLI command timed out: {string.Join(" ", args)}");
		}

		return new CliRunResult(
			process.ExitCode,
			stdoutTask.GetAwaiter().GetResult(),
			stderrTask.GetAwaiter().GetResult());
	}

	private CliRunResult RunCliAndKillAfter(int killAfterMs, params string[] args)
	{
		var processStartInfo = new ProcessStartInfo(CliPath!)
		{
			UseShellExecute = false,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
		};

		foreach (var arg in args)
			processStartInfo.ArgumentList.Add(arg);

		if (!ContainsOption(args, "--pid"))
		{
			processStartInfo.ArgumentList.Add("--pid");
			processStartInfo.ArgumentList.Add(App!.Id.ToString());
		}

		if (!ContainsOption(args, "--pipe-id"))
		{
			processStartInfo.ArgumentList.Add("--pipe-id");
			processStartInfo.ArgumentList.Add(PipeId!);
		}

		if (!ContainsOption(args, "--timeout-ms"))
		{
			processStartInfo.ArgumentList.Add("--timeout-ms");
			processStartInfo.ArgumentList.Add("5000");
		}

		processStartInfo.ArgumentList.Add("--no-inject");

		using var process = Process.Start(processStartInfo);
		Assert.IsNotNull(process);
		var stdoutTask = process!.StandardOutput.ReadToEndAsync();
		var stderrTask = process.StandardError.ReadToEndAsync();
		if (process.WaitForExit(killAfterMs))
			Assert.Fail($"CLI command exited before cancellation: {string.Join(" ", args)}");

		process.Kill(entireProcessTree: true);
		process.WaitForExit(5_000);

		return new CliRunResult(
			process.ExitCode,
			stdoutTask.GetAwaiter().GetResult(),
			stderrTask.GetAwaiter().GetResult());
	}

	private void AssertPipeEventuallyIdle()
	{
		var stopAt = DateTimeOffset.UtcNow.AddSeconds(5);
		CliRunResult? lastResult = null;
		while (DateTimeOffset.UtcNow < stopAt)
		{
			lastResult = RunCliNoInject("pipe", "status");
			if (IsPipeIdle(lastResult))
				return;

			System.Threading.Thread.Sleep(100);
		}

		Assert.Fail($"Pipe did not become idle after cancellation.{Environment.NewLine}{lastResult}");
	}

	private static bool IsPipeIdle(CliRunResult result)
	{
		if (result.ExitCode != 0 || result.StdoutLines.Count != 1)
			return false;

		using var json = JsonDocument.Parse(result.StdoutLines[0]);
		if (!json.RootElement.GetProperty("ok").GetBoolean())
			return false;

		var data = json.RootElement.GetProperty("data");
		return !data.GetProperty("isBusy").GetBoolean() &&
			!data.GetProperty("isSending").GetBoolean() &&
			GetArrayLengthOrZero(data, "activeSubscriptions") == 0;
	}

	private static int GetArrayLengthOrZero(JsonElement value, string propertyName)
	{
		return value.TryGetProperty(propertyName, out var property) ?
			property.GetArrayLength() :
			0;
	}

	private static bool ContainsOption(IReadOnlyList<string> args, string optionName)
	{
		return args.Any(arg => string.Equals(arg, optionName, StringComparison.OrdinalIgnoreCase));
	}

	private Process StartExampleApp(bool waitForMainWindow, params string[] args)
	{
		var processStartInfo = new ProcessStartInfo(ExampleAppPath!)
		{
			WorkingDirectory = Path.GetDirectoryName(ExampleAppPath!)!,
			UseShellExecute = true,
			Arguments = string.Join(" ", args),
		};

		var process = Process.Start(processStartInfo);
		Assert.IsNotNull(process);

		if (waitForMainWindow)
			WaitForMainWindow(process!);

		return process!;
	}

	private static string NewPipeId(string prefix, Process process)
	{
		return $"{prefix}-{process.Id}-{Guid.NewGuid():N}";
	}

	private static string? ResolveExampleAppPath()
	{
		var root = FindRepoRoot();
		var candidates = new[]
		{
			Path.Combine(root, "WpfPilot.ExampleApp", "bin", "x64", "Debug", "net8.0-windows", "WpfPilot.ExampleApp.exe"),
			Path.Combine(root, "WpfPilot.ExampleApp", "bin", "x64", "Release", "net8.0-windows", "WpfPilot.ExampleApp.exe"),
			Path.Combine(root, "WpfPilot.ExampleApp", "bin", "x86", "Release", "net8.0-windows", "WpfPilot.ExampleApp.exe"),
			Path.Combine(root, "WpfPilot.ExampleApp", "bin", "x86", "Debug", "net8.0-windows", "WpfPilot.ExampleApp.exe"),
		};

		return candidates.FirstOrDefault(File.Exists);
	}

	private static string? ResolveWinFormsExampleAppPath()
	{
		var root = FindRepoRoot();
		var candidates = new[]
		{
			Path.Combine(root, "WpfPilot.WinFormsExampleApp", "bin", "x64", "Debug", "net8.0-windows", "WpfPilot.WinFormsExampleApp.exe"),
			Path.Combine(root, "WpfPilot.WinFormsExampleApp", "bin", "x64", "Release", "net8.0-windows", "WpfPilot.WinFormsExampleApp.exe"),
			Path.Combine(root, "WpfPilot.WinFormsExampleApp", "bin", "x86", "Release", "net8.0-windows", "WpfPilot.WinFormsExampleApp.exe"),
			Path.Combine(root, "WpfPilot.WinFormsExampleApp", "bin", "x86", "Debug", "net8.0-windows", "WpfPilot.WinFormsExampleApp.exe"),
		};

		return candidates.FirstOrDefault(File.Exists);
	}

	private static string FindRepoRoot()
	{
		var directory = new DirectoryInfo(AppContext.BaseDirectory);
		while (directory is not null)
		{
			if (File.Exists(Path.Combine(directory.FullName, "WpfPilot.sln")))
				return directory.FullName;

			directory = directory.Parent;
		}

		throw new InvalidOperationException("Could not locate repository root from test output directory.");
	}

	private static void WaitForMainWindow(Process process)
	{
		var stopAt = DateTimeOffset.UtcNow.AddSeconds(10);
		while (DateTimeOffset.UtcNow < stopAt)
		{
			process.Refresh();
			if (process.HasExited)
				Assert.Fail($"Example app exited before its main window was ready. ExitCode={process.ExitCode}");

			if (process.MainWindowHandle != IntPtr.Zero)
				return;

			System.Threading.Thread.Sleep(100);
		}

		Assert.Fail("Timed out waiting for the ExampleApp main window.");
	}

	private static void ServeHelloAndSilentStream(ReusableNamedPipeServer server, string pipeName)
	{
		RespondHello(server, pipeName);

		var start = server.WaitForNextCommand();
		Assert.IsNotNull(start);
		Assert.AreEqual(nameof(StartSendingCommand), GetKind(start!.Value.Value));
		start.Value.HoldConnectionOpen!();
		start.Value.Respond(new Dictionary<string, object>
		{
			["SubscriptionId"] = "sub-timeout",
			["StreamKind"] = "event-log",
			["Status"] = "started",
		});

		var disconnected = server.WaitForNextCommand();
		Assert.IsNull(disconnected);
	}

	private static void ServeHelloKillTargetAndExpectDisconnect(ReusableNamedPipeServer server, string pipeName, Process targetProcess)
	{
		RespondHello(server, pipeName);
		KillProcess(targetProcess);

		var command = server.WaitForNextCommand();
		Assert.IsNull(command);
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

	private static void StopProcess(Process? process)
	{
		if (process is null)
			return;

		try
		{
			KillProcess(process);
		}
		catch (InvalidOperationException)
		{
		}
		finally
		{
			process.Dispose();
		}
	}

	private string? CliPath { get; set; }
	private string? ExampleAppPath { get; set; }
	private string? PipeId { get; set; }
	private Process? App { get; set; }

	private sealed record CliRunResult(int ExitCode, string Stdout, string Stderr)
	{
		public IReadOnlyList<string> StdoutLines { get; } = Stdout
			.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries)
			.Select(x => x.Trim())
			.Where(x => x.Length != 0)
			.ToArray();

		public override string ToString()
		{
			return $"ExitCode={ExitCode}{Environment.NewLine}STDOUT:{Environment.NewLine}{Stdout}{Environment.NewLine}STDERR:{Environment.NewLine}{Stderr}";
		}
	}
}
