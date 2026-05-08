namespace WpfPilot.Cli.Tests;

using System.Linq;
using NUnit.Framework;
using WpfPilot.Cli.Commands;

[TestFixture]
public sealed class CommandParsingTests
{
	[Test]
	public void RootContainsExpectedCommands()
	{
		var definition = CliRootCommand.Create();
		var commandNames = definition.Root.Subcommands.Select(x => x.Name).ToArray();

		CollectionAssert.AreEquivalent(
			new[]
			{
				"processes",
				"ping",
				"pipe",
				"tree",
				"find",
				"node",
				"props",
				"selectors",
				"screenshot",
				"wait",
				"stream",
				"click",
				"focus",
				"type",
				"key",
				"set",
				"raise",
				"invoke",
			},
			commandNames);
	}

	[Test]
	public void PipeContainsStatusCommand()
	{
		var definition = CliRootCommand.Create();
		var pipeCommand = definition.Root.Subcommands.Single(x => x.Name == "pipe");

		Assert.True(pipeCommand.Subcommands.Any(x => x.Name == "status"));
	}

	[Test]
	public void StreamContainsExpectedSubcommands()
	{
		var definition = CliRootCommand.Create();
		var streamCommand = definition.Root.Subcommands.Single(x => x.Name == "stream");
		var commandNames = streamCommand.Subcommands.Select(x => x.Name).ToArray();

		CollectionAssert.AreEquivalent(
			new[]
			{
				"visual-tree",
				"visual-tree-delta",
				"screenshot",
				"event-log",
			},
			commandNames);
	}

	[Test]
	public void SharedOptionsBindOnSubcommands()
	{
		var definition = CliRootCommand.Create();
		var result = definition.Root.Parse(
			"tree --pid 123 --timeout-ms 42 --format text --pretty --debug --no-inject --pipe-id session-a --allow-actions --allow-arbitrary-invoke --after target",
			new System.CommandLine.ParserConfiguration());

		Assert.IsEmpty(result.Errors);
		Assert.AreEqual(123, result.GetValue(definition.Options.ProcessId));
		Assert.AreEqual(42, result.GetValue(definition.Options.TimeoutMs));
		Assert.AreEqual("text", result.GetValue(definition.Options.Format));
		Assert.True(result.GetValue(definition.Options.Pretty));
		Assert.True(result.GetValue(definition.Options.Debug));
		Assert.True(result.GetValue(definition.Options.NoInject));
		Assert.AreEqual("session-a", result.GetValue(definition.Options.PipeId));
		Assert.True(result.GetValue(definition.Options.AllowActions));
		Assert.True(result.GetValue(definition.Options.AllowArbitraryInvoke));
		Assert.AreEqual("target", result.GetValue(definition.Options.After));
	}

	[Test]
	public void SharedOptionsUseDefaults()
	{
		var definition = CliRootCommand.Create();
		var result = definition.Root.Parse("ping --pid 123", new System.CommandLine.ParserConfiguration());

		Assert.IsEmpty(result.Errors);
		Assert.AreEqual(10000, result.GetValue(definition.Options.TimeoutMs));
		Assert.AreEqual("json", result.GetValue(definition.Options.Format));
		Assert.False(result.GetValue(definition.Options.Pretty));
		Assert.False(result.GetValue(definition.Options.Debug));
		Assert.False(result.GetValue(definition.Options.NoInject));
		Assert.False(result.GetValue(definition.Options.AllowActions));
		Assert.False(result.GetValue(definition.Options.AllowArbitraryInvoke));
		Assert.AreEqual("none", result.GetValue(definition.Options.After));
	}

	[Test]
	public void FormatRejectsUnknownValue()
	{
		var definition = CliRootCommand.Create();
		var result = definition.Root.Parse("tree --format yaml", new System.CommandLine.ParserConfiguration());

		Assert.IsNotEmpty(result.Errors);
	}

	[Test]
	public void UnknownCommandHasParserError()
	{
		var definition = CliRootCommand.Create();
		var result = definition.Root.Parse("unknown", new System.CommandLine.ParserConfiguration());

		Assert.IsNotEmpty(result.Errors);
	}
}
