namespace WpfPilot.Cli.Tests;

using System;
using System.IO;
using System.Text.Json;
using NUnit.Framework;

[TestFixture]
public sealed class NoOpCommandHandlerTests
{
	[TestCase("ping --pid 123", "ping")]
	[TestCase("pipe status --pid 123", "pipe status")]
	[TestCase("tree --pid 123", "tree")]
	[TestCase("find --pid 123", "find")]
	[TestCase("node --pid 123", "node")]
	[TestCase("props --pid 123", "props")]
	[TestCase("selectors --pid 123", "selectors")]
	[TestCase("screenshot --pid 123", "screenshot")]
	[TestCase("wait --pid 123", "wait")]
	[TestCase("stream visual-tree --pid 123", "stream visual-tree")]
	[TestCase("stream visual-tree-delta --pid 123", "stream visual-tree-delta")]
	[TestCase("stream screenshot --pid 123", "stream screenshot")]
	[TestCase("stream event-log --pid 123", "stream event-log")]
	[TestCase("click --pid 123", "click")]
	[TestCase("focus --pid 123", "focus")]
	[TestCase("type --pid 123", "type")]
	[TestCase("key --pid 123", "key")]
	[TestCase("set --pid 123", "set")]
	[TestCase("raise --pid 123", "raise")]
	[TestCase("invoke --pid 123", "invoke")]
	public void PlannedCommandsReturnStableNotImplementedEnvelope(string commandLine, string expectedCommand)
	{
		var result = RunProgram(commandLine);

		Assert.AreEqual(9, result.ExitCode);
		using var json = JsonDocument.Parse(result.Output);
		Assert.False(json.RootElement.GetProperty("ok").GetBoolean());
		Assert.AreEqual(expectedCommand, json.RootElement.GetProperty("command").GetString());
		Assert.AreEqual("not-implemented", json.RootElement.GetProperty("error").GetProperty("code").GetString());
		StringAssert.DoesNotContain("Exception", result.Output);
	}

	[Test]
	public void AppAttachingCommandsRequireExactlyOneTargetSelector()
	{
		var result = RunProgram("ping --pid 123 --process Example");

		Assert.AreEqual(1, result.ExitCode);
		using var json = JsonDocument.Parse(result.Output);
		Assert.False(json.RootElement.GetProperty("ok").GetBoolean());
		Assert.AreEqual("invalid-arguments", json.RootElement.GetProperty("error").GetProperty("code").GetString());
	}

	private static ProgramResult RunProgram(string commandLine)
	{
		var previousOutput = Console.Out;
		var previousError = Console.Error;
		var output = new StringWriter();
		var error = new StringWriter();

		try
		{
			Console.SetOut(output);
			Console.SetError(error);
			var exitCode = Program.Main(commandLine.Split(' ', StringSplitOptions.RemoveEmptyEntries));
			return new ProgramResult(exitCode, output.ToString(), error.ToString());
		}
		finally
		{
			Console.SetOut(previousOutput);
			Console.SetError(previousError);
		}
	}

	private sealed record ProgramResult(int ExitCode, string Output, string Error);
}
