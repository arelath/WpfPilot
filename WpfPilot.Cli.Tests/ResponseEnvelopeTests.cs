namespace WpfPilot.Cli.Tests;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using NUnit.Framework;
using WpfPilot.Cli.Output;
using WpfPilot.Cli.Services;
using WpfPilot.Cli.Targeting;

[TestFixture]
public sealed class ResponseEnvelopeTests
{
	[Test]
	public void SuccessEnvelopeSerializesExpectedJsonShape()
	{
		var factory = new CliResponseFactory();
		var response = factory.Success(
			"tree",
			new TargetInfo(123, "App", "Main", "x64", "dotnet", true),
			new { nodeCount = 2 });
		var output = new StringWriter();

		new CliOutput(output).Write(response, CliOutputOptions.Json);

		using var json = JsonDocument.Parse(output.ToString());
		Assert.True(json.RootElement.GetProperty("ok").GetBoolean());
		Assert.AreEqual("tree", json.RootElement.GetProperty("command").GetString());
		Assert.AreEqual(123, json.RootElement.GetProperty("target").GetProperty("pid").GetInt32());
		Assert.AreEqual(2, json.RootElement.GetProperty("data").GetProperty("nodeCount").GetInt32());
		Assert.False(json.RootElement.TryGetProperty("error", out _));
	}

	[Test]
	public void ErrorEnvelopeSerializesExpectedJsonShape()
	{
		var factory = new CliResponseFactory();
		var response = factory.Error("find", new CliError("no-match", "No matching node was found.", new { selector = "Button" }));
		var output = new StringWriter();

		new CliOutput(output).Write(response, CliOutputOptions.Json);

		using var json = JsonDocument.Parse(output.ToString());
		Assert.False(json.RootElement.GetProperty("ok").GetBoolean());
		Assert.AreEqual("find", json.RootElement.GetProperty("command").GetString());
		Assert.AreEqual("no-match", json.RootElement.GetProperty("error").GetProperty("code").GetString());
		Assert.AreEqual("Button", json.RootElement.GetProperty("error").GetProperty("details").GetProperty("selector").GetString());
		Assert.False(json.RootElement.TryGetProperty("data", out _));
	}

	[Test]
	public void PrettyJsonUsesIndentedOutput()
	{
		var response = new CliResponseFactory().Success("ping", null, new { ok = true });
		var output = new StringWriter();

		new CliOutput(output).Write(response, new CliOutputOptions("json", true));

		StringAssert.Contains(Environment.NewLine, output.ToString());
		StringAssert.Contains("  \"ok\"", output.ToString());
	}

	[Test]
	public void JsonHidesNullAndEmptyPropertiesByDefault()
	{
		var response = new CliResponseFactory().Success(
			"ping",
			null,
			new
			{
				emptyObject = new { },
				emptyArray = Array.Empty<string>(),
				emptyString = string.Empty,
				value = "present",
			});
		var output = new StringWriter();

		new CliOutput(output).Write(response, CliOutputOptions.Json);

		using var json = JsonDocument.Parse(output.ToString());
		Assert.False(json.RootElement.TryGetProperty("target", out _));
		Assert.False(json.RootElement.TryGetProperty("diagnostics", out _));
		Assert.False(json.RootElement.GetProperty("data").TryGetProperty("emptyObject", out _));
		Assert.False(json.RootElement.GetProperty("data").TryGetProperty("emptyArray", out _));
		Assert.False(json.RootElement.GetProperty("data").TryGetProperty("emptyString", out _));
		Assert.AreEqual("present", json.RootElement.GetProperty("data").GetProperty("value").GetString());
	}

	[Test]
	public void JsonCanShowNullAndEmptyProperties()
	{
		var response = new CliResponseFactory().Success(
			"ping",
			null,
			new
			{
				emptyObject = new { },
				emptyArray = Array.Empty<string>(),
				emptyString = string.Empty,
			});
		var output = new StringWriter();

		new CliOutput(output).Write(response, new CliOutputOptions("json", false, HideEmpty: false));

		using var json = JsonDocument.Parse(output.ToString());
		Assert.AreEqual(JsonValueKind.Null, json.RootElement.GetProperty("target").ValueKind);
		Assert.AreEqual(0, json.RootElement.GetProperty("diagnostics").GetArrayLength());
		Assert.AreEqual(0, json.RootElement.GetProperty("data").GetProperty("emptyObject").EnumerateObject().Count());
		Assert.AreEqual(0, json.RootElement.GetProperty("data").GetProperty("emptyArray").GetArrayLength());
		Assert.AreEqual(string.Empty, json.RootElement.GetProperty("data").GetProperty("emptyString").GetString());
	}

	[Test]
	public void JsonOutputShortensGuidTargetIdsByDefault()
	{
		const string rootId = "11111111-2222-3333-4444-555566667777";
		const string childId = "aaaaaaaa-bbbb-cccc-dddd-eeeeffff0000";
		var response = new CliResponseFactory().Success(
			"tree",
			null,
			new TreeSnapshotResult(
				"flat",
				new[] { rootId },
				2,
				2,
				false,
				new[]
				{
					new TreeNodeResult(rootId, "Window", null, new[] { childId }, 0, 0, string.Empty, new Dictionary<string, object?>(), Array.Empty<TreeNodeResult>()),
					new TreeNodeResult(childId, "Button", rootId, Array.Empty<string>(), 1, 0, string.Empty, new Dictionary<string, object?>(), Array.Empty<TreeNodeResult>()),
				},
				Array.Empty<TreeNodeResult>(),
				Array.Empty<string>()));
		var output = new StringWriter();

		new CliOutput(output).Write(response, new CliOutputOptions("json", false, HideEmpty: false));

		using var json = JsonDocument.Parse(output.ToString());
		var data = json.RootElement.GetProperty("data");
		Assert.False(data.TryGetProperty("rootIds", out _));
		Assert.AreEqual("66667777", data.GetProperty("nodes")[0].GetProperty("targetId").GetString());
		Assert.AreEqual("ffff0000", data.GetProperty("nodes")[0].GetProperty("childIds")[0].GetString());
		Assert.AreEqual("66667777", data.GetProperty("nodes")[1].GetProperty("parentId").GetString());
		Assert.False(data.GetProperty("nodes")[0].TryGetProperty("depth", out _));
		Assert.False(data.GetProperty("nodes")[0].TryGetProperty("index", out _));
	}

	[Test]
	public void JsonOutputPrunesRootIdsFromDynamicPayloads()
	{
		var response = new CliResponseFactory().Success(
			"tree",
			null,
			new
			{
				rootIds = new[] { "root" },
				nodes = new[] { new { targetId = "root" } },
			});
		var output = new StringWriter();

		new CliOutput(output).Write(response, new CliOutputOptions("json", false, HideEmpty: false, UseShortIds: false));

		using var json = JsonDocument.Parse(output.ToString());
		var data = json.RootElement.GetProperty("data");
		Assert.False(data.TryGetProperty("rootIds", out _));
		Assert.AreEqual("root", data.GetProperty("nodes")[0].GetProperty("targetId").GetString());
	}

	[Test]
	public void JsonOutputCanKeepFullGuidTargetIds()
	{
		const string targetId = "11111111-2222-3333-4444-555566667777";
		var response = new CliResponseFactory().Success(
			"node",
			null,
			new { targetId });
		var output = new StringWriter();

		new CliOutput(output).Write(response, new CliOutputOptions("json", false, HideEmpty: false, UseShortIds: false));

		using var json = JsonDocument.Parse(output.ToString());
		Assert.AreEqual(targetId, json.RootElement.GetProperty("data").GetProperty("targetId").GetString());
	}

	[Test]
	public void TextOutputWritesCompactSuccessLine()
	{
		var response = new CliResponseFactory().Success("tree", null, new { nodeCount = 2 });
		var output = new StringWriter();

		new CliOutput(output).Write(response, new CliOutputOptions("text", false));

		Assert.AreEqual($"OK tree{Environment.NewLine}", output.ToString());
	}

	[Test]
	public void TextOutputWritesFlatTree()
	{
		var response = new CliResponseFactory().Success(
			"tree",
			null,
			new TreeSnapshotResult(
				"flat",
				new[] { "root" },
				2,
				2,
				false,
				new[]
				{
					new TreeNodeResult("save", "Button", "root", Array.Empty<string>(), 1, 0, "/Window[0]/Button[0]", new Dictionary<string, object?> { ["Name"] = "Save", ["Text"] = "Save Button", ["IsVisible"] = true }, Array.Empty<TreeNodeResult>()),
					new TreeNodeResult("root", "Window", null, new[] { "save" }, 0, 0, "/Window[0]", new Dictionary<string, object?> { ["Name"] = "Main", ["IsVisible"] = true }, Array.Empty<TreeNodeResult>()),
				},
				Array.Empty<TreeNodeResult>(),
				new[] { "Name", "Text", "IsVisible" }));
		var output = new StringWriter();

		new CliOutput(output).Write(response, new CliOutputOptions("text", false));

		var expected =
			$"tree flat returned=2 total=2{Environment.NewLine}" +
			$"- Window targetId=root path=\"/Window[0]\" IsVisible=true Name=\"Main\"{Environment.NewLine}" +
			$"  - Button targetId=save path=\"/Window[0]/Button[0]\" IsVisible=true Name=\"Save\" Text=\"Save Button\"{Environment.NewLine}";
		Assert.AreEqual(expected, output.ToString());
	}

	[Test]
	public void TextOutputWritesNestedTree()
	{
		var child = new TreeNodeResult("open", "MenuItem", "file", Array.Empty<string>(), 2, 0, string.Empty, new Dictionary<string, object?> { ["Name"] = "Open" }, Array.Empty<TreeNodeResult>());
		var root = new TreeNodeResult("file", "MenuItem", null, new[] { "open" }, 1, 0, string.Empty, new Dictionary<string, object?> { ["Name"] = "File" }, new[] { child });
		var response = new CliResponseFactory().Success(
			"tree",
			null,
			new TreeSnapshotResult(
				"nested",
				new[] { "file" },
				2,
				2,
				false,
				Array.Empty<TreeNodeResult>(),
				new[] { root },
				new[] { "Name" }));
		var output = new StringWriter();

		new CliOutput(output).Write(response, new CliOutputOptions("text", false));

		var expected =
			$"tree nested returned=2 total=2{Environment.NewLine}" +
			$"- MenuItem targetId=file Name=\"File\"{Environment.NewLine}" +
			$"  - MenuItem targetId=open Name=\"Open\"{Environment.NewLine}";
		Assert.AreEqual(expected, output.ToString());
	}

	[Test]
	public void TextOutputShortensGuidTargetIdsByDefault()
	{
		const string targetId = "11111111-2222-3333-4444-555566667777";
		var response = new CliResponseFactory().Success(
			"tree",
			null,
			new TreeSnapshotResult(
				"flat",
				new[] { targetId },
				1,
				1,
				false,
				new[] { new TreeNodeResult(targetId, "Button", null, Array.Empty<string>(), 0, 0, string.Empty, new Dictionary<string, object?>(), Array.Empty<TreeNodeResult>()) },
				Array.Empty<TreeNodeResult>(),
				Array.Empty<string>()));
		var output = new StringWriter();

		new CliOutput(output).Write(response, new CliOutputOptions("text", false));

		var expected =
			$"tree flat returned=1 total=1{Environment.NewLine}" +
			$"- Button targetId=66667777{Environment.NewLine}";
		Assert.AreEqual(expected, output.ToString());
	}

	[Test]
	public void TextOutputWritesCompactErrorLine()
	{
		var response = new CliResponseFactory().Error("find", new CliError("no-match", "No matching node was found."));
		var output = new StringWriter();

		new CliOutput(output).Write(response, new CliOutputOptions("text", false));

		Assert.AreEqual($"ERROR find no-match: No matching node was found.{Environment.NewLine}", output.ToString());
	}

	[Test]
	public void DiagnosticsAreIncludedInJsonAndWrittenToError()
	{
		var response = new CliResponseFactory().Success(
			"ping",
			null,
			new { },
			new[] { "diagnostic line" });
		var output = new StringWriter();
		var error = new StringWriter();

		new CliOutput(output, error).Write(response, CliOutputOptions.Json);

		using var json = JsonDocument.Parse(output.ToString());
		Assert.AreEqual("diagnostic line", json.RootElement.GetProperty("diagnostics")[0].GetString());
		Assert.AreEqual($"diagnostic line{Environment.NewLine}", error.ToString());
	}
}
