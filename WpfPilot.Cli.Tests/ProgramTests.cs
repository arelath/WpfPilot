namespace WpfPilot.Cli.Tests;

using System;
using System.IO;
using NUnit.Framework;
using WpfPilot.Cli;

[TestFixture]
[NonParallelizable]
public sealed class ProgramTests
{
	[Test]
	public void MainWithoutArgumentsPrintsHelp()
	{
		var previousOutput = Console.Out;
		var previousError = Console.Error;
		var output = new StringWriter();
		var error = new StringWriter();
		try
		{
			Console.SetOut(output);
			Console.SetError(error);

			var exitCode = Program.Main(Array.Empty<string>());

			Assert.AreEqual(0, exitCode);
			StringAssert.Contains("Usage:", output.ToString());
			StringAssert.Contains("processes", output.ToString());
			Assert.AreEqual(string.Empty, error.ToString());
		}
		finally
		{
			Console.SetOut(previousOutput);
			Console.SetError(previousError);
		}
	}
}
