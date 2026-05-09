namespace WpfPilot.Cli.Tests;

using System;
using System.CommandLine;
using System.IO;
using System.Linq;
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
			Assert.True(defaults.Common.UseShortIds);
			Assert.AreEqual(1_000, defaults.Commands.Stream.IntervalMs);

			using var document = JsonDocument.Parse(File.ReadAllText(path));
			var root = document.RootElement;
			Assert.AreEqual(1, root.GetProperty("schemaVersion").GetInt32());
			Assert.False(root.GetProperty("common").GetProperty("pretty").GetBoolean());
			Assert.True(root.GetProperty("common").GetProperty("hideEmpty").GetBoolean());
			Assert.True(root.GetProperty("common").GetProperty("useShortIds").GetBoolean());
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
		defaults.Common.UseShortIds = false;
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
		var useShortIdsTrue = Parse(definition.Root, "ping --pid 123 --use-short-ids true");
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
		Assert.True(useShortIdsTrue.GetValue(definition.Options.UseShortIds));
		Assert.False(Parse(definition.Root, "ping --pid 123").GetValue(definition.Options.UseShortIds));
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

	[Test]
	public void ConfigGetCreatesMissingFileAndReturnsNoOverrides()
	{
		var path = CreateTempDefaultsPath();
		try
		{
			var output = RunProgram(new[] { "config", "get", "--hide-empty", "false" }, path, out var exitCode);

			Assert.AreEqual(0, exitCode);
			Assert.True(File.Exists(path));

			using var document = JsonDocument.Parse(output);
			var data = document.RootElement.GetProperty("data");
			Assert.AreEqual(path, data.GetProperty("defaultsPath").GetString());
			var values = data.GetProperty("values");
			Assert.AreEqual(0, values.EnumerateObject().Count());
		}
		finally
		{
			DeleteTempDefaults(path);
		}
	}

	[Test]
	public void ConfigGetReturnsOnlyOverrides()
	{
		var path = CreateTempDefaultsPath();
		try
		{
			RunProgram(new[] { "config", "set", "common.pretty", "true" }, path, out var prettyExitCode);
			RunProgram(new[] { "config", "set", "commands.tree.limit", "200" }, path, out var limitExitCode);
			RunProgram(new[] { "config", "set", "commands.tree.typeNames", "Button,TextBlock" }, path, out var typeNamesExitCode);
			Assert.AreEqual(0, prettyExitCode);
			Assert.AreEqual(0, limitExitCode);
			Assert.AreEqual(0, typeNamesExitCode);

			var output = RunProgram(new[] { "config", "get", "--hide-empty", "false", "--pretty", "false" }, path, out var exitCode);

			Assert.AreEqual(0, exitCode);
			using var document = JsonDocument.Parse(output);
			var values = document.RootElement.GetProperty("data").GetProperty("values");
			Assert.False(values.TryGetProperty("schemaVersion", out _));
			Assert.True(values.GetProperty("common").GetProperty("pretty").GetBoolean());
			Assert.False(values.GetProperty("common").TryGetProperty("hideEmpty", out _));
			var tree = values.GetProperty("commands").GetProperty("tree");
			Assert.AreEqual(200, tree.GetProperty("limit").GetInt32());
			Assert.AreEqual("Button", tree.GetProperty("typeNames")[0].GetString());
			Assert.AreEqual("TextBlock", tree.GetProperty("typeNames")[1].GetString());
			Assert.False(tree.TryGetProperty("shape", out _));
			Assert.False(values.GetProperty("commands").TryGetProperty("find", out _));
		}
		finally
		{
			DeleteTempDefaults(path);
		}
	}

	[Test]
	public void ConfigGetReturnsSingleValue()
	{
		var path = CreateTempDefaultsPath();
		try
		{
			var output = RunProgram(new[] { "config", "get", "common.pretty" }, path, out var exitCode);

			Assert.AreEqual(0, exitCode);
			using var document = JsonDocument.Parse(output);
			var data = document.RootElement.GetProperty("data");
			Assert.AreEqual("common.pretty", data.GetProperty("path").GetString());
			Assert.False(data.GetProperty("value").GetBoolean());
		}
		finally
		{
			DeleteTempDefaults(path);
		}
	}

	[Test]
	public void ConfigGetUsesPrettyDefaultFromConfig()
	{
		var path = CreateTempDefaultsPath();
		try
		{
			var defaults = CliDefaults.CreateBuiltIn();
			defaults.Common.Pretty = true;
			File.WriteAllText(path, CliDefaultsStore.Serialize(defaults));

			var output = RunProgram(new[] { "config", "get", "common.pretty" }, path, out var exitCode);

			Assert.AreEqual(0, exitCode);
			StringAssert.StartsWith("{" + Environment.NewLine, output);
			StringAssert.Contains(Environment.NewLine + "  \"ok\": true,", output);
			using var document = JsonDocument.Parse(output);
			Assert.True(document.RootElement.GetProperty("data").GetProperty("value").GetBoolean());
		}
		finally
		{
			DeleteTempDefaults(path);
		}
	}

	[Test]
	public void ConfigGetCommandLineCanDisablePrettyDefault()
	{
		var path = CreateTempDefaultsPath();
		try
		{
			var defaults = CliDefaults.CreateBuiltIn();
			defaults.Common.Pretty = true;
			File.WriteAllText(path, CliDefaultsStore.Serialize(defaults));

			var output = RunProgram(new[] { "config", "get", "common.pretty", "--pretty", "false" }, path, out var exitCode);

			Assert.AreEqual(0, exitCode);
			StringAssert.StartsWith("{\"ok\":true,", output);
		}
		finally
		{
			DeleteTempDefaults(path);
		}
	}

	[Test]
	public void ConfigGetTextValuesUsePrettyDefault()
	{
		var path = CreateTempDefaultsPath();
		try
		{
			var defaults = CliDefaults.CreateBuiltIn();
			defaults.Common.Format = "text";
			defaults.Common.Pretty = true;
			defaults.Commands.Tree.Props = new() { "Name" };
			File.WriteAllText(path, CliDefaultsStore.Serialize(defaults));

			var output = RunProgram(new[] { "config", "get" }, path, out var exitCode);

			Assert.AreEqual(0, exitCode);
			StringAssert.StartsWith("{" + Environment.NewLine, output);
			StringAssert.Contains(Environment.NewLine + "  \"common\": {", output);
			StringAssert.Contains(Environment.NewLine + "    \"format\": \"text\",", output);
			StringAssert.Contains(Environment.NewLine + "    \"pretty\": true", output);
			StringAssert.Contains(Environment.NewLine + "      \"props\": [", output);
		}
		finally
		{
			DeleteTempDefaults(path);
		}
	}

	[Test]
	public void ConfigGetTextValuesCanDisablePrettyDefault()
	{
		var path = CreateTempDefaultsPath();
		try
		{
			var defaults = CliDefaults.CreateBuiltIn();
			defaults.Common.Format = "text";
			defaults.Common.Pretty = true;
			defaults.Commands.Tree.Props = new() { "Name" };
			File.WriteAllText(path, CliDefaultsStore.Serialize(defaults));

			var output = RunProgram(new[] { "config", "get", "--pretty", "false" }, path, out var exitCode);

			Assert.AreEqual(0, exitCode);
			StringAssert.StartsWith("{\"common\":{\"format\":\"text\",\"pretty\":true}", output);
		}
		finally
		{
			DeleteTempDefaults(path);
		}
	}

	[Test]
	public void ConfigSetWritesBooleanIntegerAndStringListValues()
	{
		var path = CreateTempDefaultsPath();
		try
		{
			RunProgram(new[] { "config", "set", "common.pretty", "true" }, path, out var prettyExitCode);
			RunProgram(new[] { "config", "set", "commands.tree.limit", "200" }, path, out var limitExitCode);
			Assert.AreEqual(0, prettyExitCode);
			Assert.AreEqual(0, limitExitCode);
			var output = RunProgram(new[] { "config", "set", "commands.tree.typeNames", "Button,TextBlock" }, path, out var exitCode);

			Assert.AreEqual(0, exitCode);
			using var responseDocument = JsonDocument.Parse(output);
			var data = responseDocument.RootElement.GetProperty("data");
			Assert.AreEqual("commands.tree.typeNames", data.GetProperty("path").GetString());
			Assert.True(data.GetProperty("changed").GetBoolean());
			Assert.AreEqual("Button", data.GetProperty("value")[0].GetString());
			Assert.AreEqual("TextBlock", data.GetProperty("value")[1].GetString());

			using var fileDocument = JsonDocument.Parse(File.ReadAllText(path));
			var root = fileDocument.RootElement;
			Assert.True(root.GetProperty("common").GetProperty("pretty").GetBoolean());
			Assert.AreEqual(200, root.GetProperty("commands").GetProperty("tree").GetProperty("limit").GetInt32());
			Assert.AreEqual("Button", root.GetProperty("commands").GetProperty("tree").GetProperty("typeNames")[0].GetString());
		}
		finally
		{
			DeleteTempDefaults(path);
		}
	}

	[Test]
	public void ConfigSetSupportsJsonNullForNullablePaths()
	{
		var path = CreateTempDefaultsPath();
		try
		{
			RunProgram(new[] { "config", "set", "commands.tree.typeNames", "Button" }, path, out var setExitCode);
			Assert.AreEqual(0, setExitCode);
			var output = RunProgram(new[] { "config", "set", "commands.tree.typeNames", "null", "--json", "--hide-empty", "false" }, path, out var exitCode);

			Assert.AreEqual(0, exitCode);
			using var responseDocument = JsonDocument.Parse(output);
			Assert.AreEqual(JsonValueKind.Null, responseDocument.RootElement.GetProperty("data").GetProperty("value").ValueKind);

			using var fileDocument = JsonDocument.Parse(File.ReadAllText(path));
			Assert.AreEqual(JsonValueKind.Null, fileDocument.RootElement.GetProperty("commands").GetProperty("tree").GetProperty("typeNames").ValueKind);
		}
		finally
		{
			DeleteTempDefaults(path);
		}
	}

	[Test]
	public void ConfigClearRestoresBuiltInDefault()
	{
		var path = CreateTempDefaultsPath();
		try
		{
			RunProgram(new[] { "config", "set", "common.pretty", "true" }, path, out var setPrettyExitCode);
			RunProgram(new[] { "config", "set", "commands.tree.typeNames", "Button" }, path, out var setTypeNamesExitCode);
			Assert.AreEqual(0, setPrettyExitCode);
			Assert.AreEqual(0, setTypeNamesExitCode);

			var prettyOutput = RunProgram(new[] { "config", "clear", "common.pretty" }, path, out var prettyExitCode);
			var typeNamesOutput = RunProgram(new[] { "config", "clear", "commands.tree.typeNames", "--hide-empty", "false" }, path, out var typeNamesExitCode);

			Assert.AreEqual(0, prettyExitCode);
			Assert.AreEqual(0, typeNamesExitCode);

			using var prettyDocument = JsonDocument.Parse(prettyOutput);
			Assert.False(prettyDocument.RootElement.GetProperty("data").GetProperty("value").GetBoolean());

			using var typeNamesDocument = JsonDocument.Parse(typeNamesOutput);
			Assert.AreEqual(JsonValueKind.Null, typeNamesDocument.RootElement.GetProperty("data").GetProperty("value").ValueKind);

			using var fileDocument = JsonDocument.Parse(File.ReadAllText(path));
			Assert.False(fileDocument.RootElement.GetProperty("common").GetProperty("pretty").GetBoolean());
			Assert.AreEqual(JsonValueKind.Null, fileDocument.RootElement.GetProperty("commands").GetProperty("tree").GetProperty("typeNames").ValueKind);
		}
		finally
		{
			DeleteTempDefaults(path);
		}
	}

	[Test]
	public void ConfigResetRewritesMalformedFile()
	{
		var path = CreateTempDefaultsPath();
		try
		{
			File.WriteAllText(path, "{");

			var output = RunProgram(new[] { "config", "reset", "--yes" }, path, out var exitCode);

			Assert.AreEqual(0, exitCode);
			using var responseDocument = JsonDocument.Parse(output);
			Assert.True(responseDocument.RootElement.GetProperty("data").GetProperty("reset").GetBoolean());

			using var fileDocument = JsonDocument.Parse(File.ReadAllText(path));
			Assert.AreEqual(1, fileDocument.RootElement.GetProperty("schemaVersion").GetInt32());
			Assert.False(fileDocument.RootElement.GetProperty("common").GetProperty("pretty").GetBoolean());
		}
		finally
		{
			DeleteTempDefaults(path);
		}
	}

	[Test]
	public void ConfigSetRejectsBadValuesWithoutChangingFile()
	{
		var path = CreateTempDefaultsPath();
		try
		{
			RunProgram(new[] { "config", "set", "commands.tree.limit", "200" }, path, out var setExitCode);
			Assert.AreEqual(0, setExitCode);
			var before = File.ReadAllText(path);

			var output = RunProgram(new[] { "config", "set", "commands.tree.limit", "abc" }, path, out var exitCode);

			Assert.AreEqual(1, exitCode);
			using var document = JsonDocument.Parse(output);
			Assert.AreEqual("invalid-config-value", document.RootElement.GetProperty("error").GetProperty("code").GetString());
			Assert.AreEqual(before, File.ReadAllText(path));
		}
		finally
		{
			DeleteTempDefaults(path);
		}
	}

	[Test]
	public void ConfigSetRejectsUnknownAndObjectPaths()
	{
		var path = CreateTempDefaultsPath();
		try
		{
			var unknownOutput = RunProgram(new[] { "config", "set", "common.missing", "true" }, path, out var unknownExitCode);
			var objectOutput = RunProgram(new[] { "config", "set", "commands.tree", "value" }, path, out var objectExitCode);

			Assert.AreEqual(1, unknownExitCode);
			Assert.AreEqual(1, objectExitCode);

			using var unknownDocument = JsonDocument.Parse(unknownOutput);
			using var objectDocument = JsonDocument.Parse(objectOutput);
			Assert.AreEqual("invalid-config-path", unknownDocument.RootElement.GetProperty("error").GetProperty("code").GetString());
			Assert.AreEqual("invalid-config-path", objectDocument.RootElement.GetProperty("error").GetProperty("code").GetString());
		}
		finally
		{
			DeleteTempDefaults(path);
		}
	}

	[Test]
	public void ConfigSetPreservesUnknownFutureProperties()
	{
		var path = CreateTempDefaultsPath();
		try
		{
			File.WriteAllText(
				path,
				@"{
  ""schemaVersion"": 1,
  ""common"": {
    ""pretty"": false
  },
  ""commands"": {},
  ""future"": {
    ""enabled"": true
  }
}");

			RunProgram(new[] { "config", "set", "common.pretty", "true" }, path, out var setExitCode);
			Assert.AreEqual(0, setExitCode);

			using var document = JsonDocument.Parse(File.ReadAllText(path));
			Assert.True(document.RootElement.GetProperty("future").GetProperty("enabled").GetBoolean());
			Assert.True(document.RootElement.GetProperty("common").GetProperty("pretty").GetBoolean());
		}
		finally
		{
			DeleteTempDefaults(path);
		}
	}

	[Test]
	public void ConfigCommandsDoNotRequireTargetSelectors()
	{
		var path = CreateTempDefaultsPath();
		try
		{
			var output = RunProgram(new[] { "config", "get", "common.pretty" }, path, out var exitCode);

			Assert.AreEqual(0, exitCode);
			using var document = JsonDocument.Parse(output);
			Assert.True(document.RootElement.GetProperty("ok").GetBoolean());
			Assert.False(document.RootElement.TryGetProperty("target", out _));
		}
		finally
		{
			DeleteTempDefaults(path);
		}
	}

	private static ParseResult Parse(RootCommand root, string commandLine)
	{
		var result = root.Parse(commandLine, new ParserConfiguration());
		Assert.IsEmpty(result.Errors, commandLine);
		return result;
	}

	private static string RunProgram(string[] args, string path, out int exitCode)
	{
		var previousOutput = Console.Out;
		var previousError = Console.Error;
		var output = new StringWriter();
		var error = new StringWriter();
		try
		{
			Console.SetOut(output);
			Console.SetError(error);
			exitCode = Program.Run(args, path);
			Assert.AreEqual(string.Empty, error.ToString());
			return output.ToString();
		}
		finally
		{
			Console.SetOut(previousOutput);
			Console.SetError(previousError);
		}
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
