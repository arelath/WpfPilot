namespace WpfPilot.Cli.Tests;

using System;
using System.IO;
using System.Text.Json;
using NUnit.Framework;

[TestFixture]
[NonParallelizable]
public sealed class NoOpCommandHandlerTests
{
	[Test]
	public void AppAttachingCommandsRequireExactlyOneTargetSelector()
	{
		var result = RunProgram("ping --pid 123 --process Example --format json");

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
