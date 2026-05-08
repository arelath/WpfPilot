namespace WpfPilot.Cli.Tests;

using System;
using NUnit.Framework;
using WpfPilot.Cli.Commands;
using WpfPilot.Cli.Connection;

[TestFixture]
public sealed class CliPipeNameTests
{
	[Test]
	public void ForProcessUsesDeterministicDefaultName()
	{
		Assert.AreEqual("wpfpilot-cli-v1-pid-123", CliPipeName.ForProcess(123));
	}

	[Test]
	public void ForProcessIncludesCustomPipeId()
	{
		Assert.AreEqual("wpfpilot-cli-v1-pid-123-agent_1", CliPipeName.ForProcess(123, "agent_1"));
	}

	[Test]
	public void ForProcessCreatesUniqueNamesAcrossProcessIds()
	{
		Assert.AreNotEqual(CliPipeName.ForProcess(123), CliPipeName.ForProcess(124));
	}

	[TestCase("bad id")]
	[TestCase("bad/id")]
	[TestCase("bad\\id")]
	[TestCase("bad:id")]
	public void ForProcessRejectsInvalidPipeIds(string pipeId)
	{
		Assert.Throws<ArgumentException>(() => CliPipeName.ForProcess(123, pipeId));
	}

	[Test]
	public void ForProcessRejectsNonPositiveProcessId()
	{
		Assert.Throws<ArgumentOutOfRangeException>(() => CliPipeName.ForProcess(0));
	}

	[Test]
	public void AttachOptionsBindFromCommonOptions()
	{
		var definition = CliRootCommand.Create();
		var result = definition.Root.Parse("ping --pid 123 --no-inject --pipe-id custom --timeout-ms 42", new System.CommandLine.ParserConfiguration());

		var options = CliAttachOptions.FromParseResult(result, definition.Options);

		Assert.False(options.AllowInject);
		Assert.AreEqual("custom", options.PipeId);
		Assert.AreEqual(42, options.TimeoutMs);
	}
}
