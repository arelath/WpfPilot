namespace WpfPilot.Cli.Tests;

using System.CommandLine;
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
				"config",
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
	public void ConfigContainsExpectedSubcommands()
	{
		var definition = CliRootCommand.Create();
		var configCommand = definition.Root.Subcommands.Single(x => x.Name == "config");
		var commandNames = configCommand.Subcommands.Select(x => x.Name).ToArray();

		CollectionAssert.AreEquivalent(
			new[]
			{
				"get",
				"set",
				"clear",
				"reset",
			},
			commandNames);

		var removedPathCommand = definition.Root.Parse("config path", new System.CommandLine.ParserConfiguration());
		Assert.IsNotEmpty(removedPathCommand.Errors);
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
			"tree --pid 123 --timeout-ms 42 --format text --pretty --hide-empty false --use-short-ids false --debug --no-inject --pipe-id session-a --allow-actions --allow-arbitrary-invoke --after target",
			new System.CommandLine.ParserConfiguration());

		Assert.IsEmpty(result.Errors);
		Assert.AreEqual(123, result.GetValue(definition.Options.ProcessId));
		Assert.AreEqual(42, result.GetValue(definition.Options.TimeoutMs));
		Assert.AreEqual("text", result.GetValue(definition.Options.Format));
		Assert.True(result.GetValue(definition.Options.Pretty));
		Assert.False(result.GetValue(definition.Options.HideEmpty));
		Assert.False(result.GetValue(definition.Options.UseShortIds));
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
		Assert.True(result.GetValue(definition.Options.HideEmpty));
		Assert.True(result.GetValue(definition.Options.UseShortIds));
		Assert.False(result.GetValue(definition.Options.Debug));
		Assert.False(result.GetValue(definition.Options.NoInject));
		Assert.False(result.GetValue(definition.Options.AllowActions));
		Assert.False(result.GetValue(definition.Options.AllowArbitraryInvoke));
		Assert.AreEqual("none", result.GetValue(definition.Options.After));
	}

	[Test]
	public void ProcessesOptionsUseShowAllInsteadOfWpfOnly()
	{
		var definition = CliRootCommand.Create();
		var showAll = definition.Root.Parse("processes --show-all", new System.CommandLine.ParserConfiguration());
		var oldOption = definition.Root.Parse("processes --wpf-only", new System.CommandLine.ParserConfiguration());

		Assert.IsEmpty(showAll.Errors);
		Assert.True(showAll.GetValue(definition.ProcessesOptions.ShowAll));
		Assert.IsNotEmpty(oldOption.Errors);
	}

	[Test]
	public void ReadOnlyGapOptionsBind()
	{
		var definition = CliRootCommand.Create();

		var tree = definition.Root.Parse("tree --pid 123 --root node-1 --include-path --props none --type-names Button,TextBlock", new System.CommandLine.ParserConfiguration());
		Assert.IsEmpty(tree.Errors);
		Assert.AreEqual("node-1", tree.GetValue(definition.TreeOptions.Root));
		Assert.True(tree.GetValue(definition.TreeOptions.IncludePath));
		Assert.AreEqual("none", tree.GetValue(definition.TreeOptions.Properties));
		Assert.AreEqual("Button,TextBlock", tree.GetValue(definition.TreeOptions.TypeNames));

		var node = definition.Root.Parse("node --pid 123 --target-id node-1 --props default --subtree-depth 2", new System.CommandLine.ParserConfiguration());
		Assert.IsEmpty(node.Errors);
		Assert.AreEqual("default", node.GetValue(definition.NodeOptions.Properties));
		Assert.AreEqual(2, node.GetValue(definition.NodeOptions.SubtreeDepth));

		var find = definition.Root.Parse("find --pid 123 --name Save --include path,properties,children,ancestors", new System.CommandLine.ParserConfiguration());
		Assert.IsEmpty(find.Errors);
		Assert.AreEqual("path,properties,children,ancestors", find.GetValue(definition.FindOptions.Include));

		var propertyFilters = definition.Root.Parse("find --pid 123 --prop Name=Save;Role=Primary --contains Content=Save;Name=SaveButton --regex Name=^Save", new System.CommandLine.ParserConfiguration());
		Assert.IsEmpty(propertyFilters.Errors);
		Assert.AreEqual("Name=Save;Role=Primary", propertyFilters.GetValue(definition.FindOptions.PropertyEquals));
	}

	[Test]
	public void ActionSelectorOptionsBindOnTargetedActions()
	{
		var definition = CliRootCommand.Create();
		var cases = new[]
		{
			new ActionSelectorCase(
				"click --pid 123 --target-id node-1 --type Button --type-contains But --name SaveButton --automation-id save --text Save --prop Role=Primary --contains Content=Save --regex Name=^Save --case-sensitive --first --index 0 --require-visible --require-enabled",
				definition.ClickOptions.Selector,
				"Button",
				"But",
				IncludeText: true),
			new ActionSelectorCase(
				"focus --pid 123 --target-id node-1 --type Button --type-contains But --name SaveButton --automation-id save --text Save --prop Role=Primary --contains Content=Save --regex Name=^Save --case-sensitive --first --index 0 --require-visible --require-enabled",
				definition.FocusOptions.Selector,
				"Button",
				"But",
				IncludeText: true),
			new ActionSelectorCase(
				"set --pid 123 --target-id node-1 --type Button --type-contains But --name SaveButton --automation-id save --text Save --prop Role=Primary --contains Content=Save --regex Name=^Save --case-sensitive --first --index 0 --require-visible --require-enabled --property Text --value hi",
				definition.SetOptions.Selector,
				"Button",
				"But",
				IncludeText: true),
			new ActionSelectorCase(
				"raise --pid 123 --target-id node-1 --type Button --type-contains But --name SaveButton --automation-id save --text Save --prop Role=Primary --contains Content=Save --regex Name=^Save --case-sensitive --first --index 0 --require-visible --require-enabled --event Click",
				definition.RaiseOptions.Selector,
				"Button",
				"But",
				IncludeText: true),
			new ActionSelectorCase(
				"invoke --pid 123 --target-id node-1 --type Button --type-contains But --name SaveButton --automation-id save --text Save --prop Role=Primary --contains Content=Save --regex Name=^Save --case-sensitive --first --index 0 --require-visible --require-enabled --operation Focus",
				definition.InvokeOptions.Selector,
				"Button",
				"But",
				IncludeText: true),
			new ActionSelectorCase(
				"type --pid 123 --target-id node-1 --type TextBox --type-contains Text --name SaveButton --automation-id save --prop Role=Primary --contains Content=Save --regex Name=^Save --case-sensitive --first --index 0 --require-visible --require-enabled --text typed",
				definition.TypeOptions.Selector,
				"TextBox",
				"Text",
				IncludeText: false),
		};

		foreach (var actionCase in cases)
		{
			var command = actionCase.CommandLine;
			var result = definition.Root.Parse(command, new System.CommandLine.ParserConfiguration());
			Assert.IsEmpty(result.Errors, command);
			AssertElementSelectorValues(result, actionCase.SelectorOptions, actionCase.Type, actionCase.TypeContains, actionCase.IncludeText, command);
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

		var typeSelector = definition.Root.Parse(
			"type --pid 123 --type TextBox --type-contains Text --name TextBox1 --automation-id textBox --prop Name=TextBox1 --contains Text=Hello --regex Name=^Text --case-sensitive --first --index 0 --require-visible --require-enabled --text hello",
			new System.CommandLine.ParserConfiguration());
		Assert.IsEmpty(typeSelector.Errors);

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

	private static void AssertElementSelectorValues(ParseResult result, CliElementSelectorOptions options, string type, string typeContains, bool includeText, string command)
	{
		Assert.AreEqual("node-1", result.GetValue(options.TargetId), command);
		Assert.AreEqual(type, result.GetValue(options.Type), command);
		Assert.AreEqual(typeContains, result.GetValue(options.TypeContains), command);
		Assert.AreEqual("SaveButton", result.GetValue(options.Name), command);
		Assert.AreEqual("save", result.GetValue(options.AutomationId), command);
		if (includeText)
			Assert.AreEqual("Save", result.GetValue(options.Text), command);

		Assert.AreEqual("Role=Primary", result.GetValue(options.PropertyEquals), command);
		Assert.AreEqual("Content=Save", result.GetValue(options.PropertyContains), command);
		Assert.AreEqual("Name=^Save", result.GetValue(options.PropertyRegex), command);
		Assert.True(result.GetValue(options.CaseSensitive), command);
		Assert.True(result.GetValue(options.First), command);
		Assert.AreEqual(0, result.GetValue(options.Index), command);
		Assert.True(result.GetValue(options.RequireVisible), command);
		Assert.True(result.GetValue(options.RequireEnabled), command);
	}

	private sealed record ActionSelectorCase(
		string CommandLine,
		CliElementSelectorOptions SelectorOptions,
		string Type,
		string TypeContains,
		bool IncludeText);
}
