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
	public void ActionSelectorOptionsBindOnTargetedActions()
	{
		var definition = CliRootCommand.Create();
		var commands = new[]
		{
			"click --pid 123 --type Button --type-contains But --name SaveButton --automation-id save --text Save --prop Role=Primary --contains Content=Save --regex Name=^Save --case-sensitive --first --index 0 --require-visible --require-enabled",
			"focus --pid 123 --type Button --type-contains But --name SaveButton --automation-id save --text Save --prop Role=Primary --contains Content=Save --regex Name=^Save --case-sensitive --first --index 0 --require-visible --require-enabled",
			"set --pid 123 --type Button --type-contains But --name SaveButton --automation-id save --text Save --prop Role=Primary --contains Content=Save --regex Name=^Save --case-sensitive --first --index 0 --require-visible --require-enabled --property Text --value hi",
			"raise --pid 123 --type Button --type-contains But --name SaveButton --automation-id save --text Save --prop Role=Primary --contains Content=Save --regex Name=^Save --case-sensitive --first --index 0 --require-visible --require-enabled --event Click",
			"invoke --pid 123 --type Button --type-contains But --name SaveButton --automation-id save --text Save --prop Role=Primary --contains Content=Save --regex Name=^Save --case-sensitive --first --index 0 --require-visible --require-enabled --operation Focus",
		};

		foreach (var command in commands)
		{
			var result = definition.Root.Parse(command, new System.CommandLine.ParserConfiguration());
			Assert.IsEmpty(result.Errors, command);
		}
	}

	[Test]
	public void TypeAndKeySpecificOptionsBind()
	{
		var definition = CliRootCommand.Create();
		var type = definition.Root.Parse("type --pid 123 --target-id text --text hello --clear-first --after target", new System.CommandLine.ParserConfiguration());
		Assert.IsEmpty(type.Errors);
		Assert.AreEqual("hello", type.GetValue(definition.TypeOptions.Text));
		Assert.True(type.GetValue(definition.TypeOptions.ClearFirst));

		var key = definition.Root.Parse("key --pid 123 --keys LeftCtrl+A,Enter --foreground --delay-ms 25", new System.CommandLine.ParserConfiguration());
		Assert.IsEmpty(key.Errors);
		Assert.AreEqual("LeftCtrl+A,Enter", key.GetValue(definition.KeyOptions.Keys));
		Assert.True(key.GetValue(definition.KeyOptions.Foreground));
		Assert.AreEqual(25, key.GetValue(definition.KeyOptions.DelayMs));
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
