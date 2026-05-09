namespace WpfPilot.Cli.Tests;

using System;
using System.CommandLine;
using System.IO;
using System.Text.Json;
using NUnit.Framework;
using WpfPilot.Cli.Commands;
using WpfPilot.Cli.Configuration;
using WpfPilot.Cli.Targeting;

[TestFixture]
[NonParallelizable]
public sealed class DefaultsConfigTests
{
	[Test]
	public void LoadOrCreateCreatesCompleteDefaultsFile()
	{
		var path = CreateTempDefaultsPath();
		try
		{
			var defaults = CliDefaultsStore.LoadOrCreate(path);

			Assert.True(File.Exists(path));
			Assert.False(defaults.Common.Pretty);
			Assert.True(defaults.Common.HideEmpty);
			Assert.AreEqual(1_000, defaults.Commands.Stream.IntervalMs);

			using var document = JsonDocument.Parse(File.ReadAllText(path));
			var root = document.RootElement;
			Assert.AreEqual(1, root.GetProperty("schemaVersion").GetInt32());
			Assert.False(root.GetProperty("common").GetProperty("pretty").GetBoolean());
			Assert.True(root.GetProperty("common").GetProperty("hideEmpty").GetBoolean());
			Assert.AreEqual(1_000, root.GetProperty("commands").GetProperty("stream").GetProperty("intervalMs").GetInt32());
			Assert.AreEqual(JsonValueKind.Null, root.GetProperty("commands").GetProperty("tree").GetProperty("typeNames").ValueKind);

			var clickSelector = root.GetProperty("commands").GetProperty("click").GetProperty("selector");
			Assert.True(clickSelector.TryGetProperty("text", out var clickText));
			Assert.AreEqual(JsonValueKind.Null, clickText.ValueKind);

			var typeSelector = root.GetProperty("commands").GetProperty("type").GetProperty("selector");
			Assert.False(typeSelector.TryGetProperty("text", out _));
		}
		finally
		{
			DeleteTempDefaults(path);
		}
	}

	[Test]
	public void LoadOrCreateAddsMissingDefaultsWithoutOverwritingExistingValues()
	{
		var path = CreateTempDefaultsPath();
		try
		{
			File.WriteAllText(
				path,
				@"{
  ""schemaVersion"": 1,
  ""common"": {
    ""pretty"": true
  },
  ""commands"": {
    ""stream"": {
      ""intervalMs"": 2500
    }
  },
  ""customSetting"": 42
}");

			var defaults = CliDefaultsStore.LoadOrCreate(path);

			Assert.True(defaults.Common.Pretty);
			Assert.AreEqual(2_500, defaults.Commands.Stream.IntervalMs);

			using var document = JsonDocument.Parse(File.ReadAllText(path));
			var root = document.RootElement;
			Assert.AreEqual(42, root.GetProperty("customSetting").GetInt32());
			Assert.AreEqual(10_000, root.GetProperty("common").GetProperty("timeoutMs").GetInt32());
			Assert.AreEqual("flat", root.GetProperty("commands").GetProperty("tree").GetProperty("shape").GetString());
		}
		finally
		{
			DeleteTempDefaults(path);
		}
	}

	[Test]
	public void LoadOrCreateRejectsMalformedJson()
	{
		var path = CreateTempDefaultsPath();
		try
		{
			File.WriteAllText(path, "{");

			var exception = Assert.Throws<CliDefaultsException>(() => CliDefaultsStore.LoadOrCreate(path));

			StringAssert.Contains("not valid JSON", exception!.Message);
		}
		finally
		{
			DeleteTempDefaults(path);
		}
	}

	[Test]
	public void LoadOrCreateRejectsInvalidEnumValues()
	{
		var path = CreateTempDefaultsPath();
		try
		{
			File.WriteAllText(
				path,
				@"{
  ""schemaVersion"": 1,
  ""common"": {
    ""format"": ""yaml""
  }
}");

			var exception = Assert.Throws<CliDefaultsException>(() => CliDefaultsStore.LoadOrCreate(path));

			StringAssert.Contains("common.format", exception!.Message);
		}
		finally
		{
			DeleteTempDefaults(path);
		}
	}

	[Test]
	public void ConfigDefaultsApplyAndCommandLineOverridesThem()
	{
		var defaults = CliDefaults.CreateBuiltIn();
		defaults.Common.Process = "ConfiguredApp";
		defaults.Common.Pretty = true;
		defaults.Common.HideEmpty = true;
		defaults.Commands.Stream.IntervalMs = 2_500;
		defaults.Commands.Stream.Props = new() { "Name", "Text" };
		defaults.Commands.Tree.Props = new() { "Name", "Text" };
		defaults.Commands.Tree.TypeNames = new() { "Button", "MenuItem" };
		defaults.Commands.Find.Include = new() { "path" };

		var definition = CliRootCommand.Create(defaults);
		var stream = Parse(definition.Root, "stream visual-tree --pid 123");
		var tree = Parse(definition.Root, "tree --pid 123");
		var prettyFalse = Parse(definition.Root, "ping --pid 123 --pretty false");
		var hideEmptyFalse = Parse(definition.Root, "ping --pid 123 --hide-empty false");
		var keyFalse = Parse(definition.Root, "key --pid 123 --keys A --foreground false");
		var keyBare = Parse(definition.Root, "key --pid 123 --keys A --foreground");

		Assert.AreEqual(2_500, stream.GetValue(definition.StreamOptions.IntervalMs));
		Assert.AreEqual("Name,Text", stream.GetValue(definition.StreamOptions.Properties));
		Assert.AreEqual("Button,MenuItem", tree.GetValue(definition.TreeOptions.TypeNames));
		Assert.AreEqual("path", Parse(definition.Root, "find --pid 123").GetValue(definition.FindOptions.Include));

		var selector = TargetSelector.FromParseResult(stream, definition.Options);
		Assert.AreEqual(123, selector.ProcessId);
		Assert.IsNull(selector.ProcessName);

		Assert.False(prettyFalse.GetValue(definition.Options.Pretty));
		Assert.False(hideEmptyFalse.GetValue(definition.Options.HideEmpty));
		Assert.False(keyFalse.GetValue(definition.KeyOptions.Foreground));
		Assert.True(keyBare.GetValue(definition.KeyOptions.Foreground));
	}

	[Test]
	public void ProgramCreatesDefaultsFileBeforeShowingNoArgumentHelp()
	{
		var path = CreateTempDefaultsPath();
		var previousOutput = Console.Out;
		var previousError = Console.Error;
		var output = new StringWriter();
		var error = new StringWriter();
		try
		{
			Console.SetOut(output);
			Console.SetError(error);

			var exitCode = Program.Run(Array.Empty<string>(), path);

			Assert.AreEqual(0, exitCode);
			Assert.True(File.Exists(path));
			StringAssert.Contains("Usage:", output.ToString());
			Assert.AreEqual(string.Empty, error.ToString());
		}
		finally
		{
			Console.SetOut(previousOutput);
			Console.SetError(previousError);
			DeleteTempDefaults(path);
		}
	}

	private static ParseResult Parse(RootCommand root, string commandLine)
	{
		var result = root.Parse(commandLine, new ParserConfiguration());
		Assert.IsEmpty(result.Errors, commandLine);
		return result;
	}

	private static string CreateTempDefaultsPath()
	{
		var directory = Path.Combine(Path.GetTempPath(), "WpfPilot.Cli.Tests", Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(directory);
		return Path.Combine(directory, CliDefaultsStore.FileName);
	}

	private static void DeleteTempDefaults(string path)
	{
		var directory = Path.GetDirectoryName(path);
		if (directory is not null && Directory.Exists(directory))
			Directory.Delete(directory, recursive: true);
	}
}
