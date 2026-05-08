namespace WpfPilot.Cli.Tests;

using System;
using System.IO;
using System.Text.Json;
using NUnit.Framework;

[TestFixture]
public sealed class NoOpCommandHandlerTests
{
	[TestCase("stream visual-tree --pid 123", "stream visual-tree")]
	[TestCase("stream visual-tree-delta --pid 123", "stream visual-tree-delta")]
	[TestCase("stream screenshot --pid 123", "stream screenshot")]
	[TestCase("stream event-log --pid 123", "stream event-log")]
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
