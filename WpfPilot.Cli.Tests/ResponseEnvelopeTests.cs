namespace WpfPilot.Cli.Tests;

using System;
using System.IO;
using System.Text.Json;
using NUnit.Framework;
using WpfPilot.Cli.Output;
using WpfPilot.Cli.Targeting;

[TestFixture]
public sealed class ResponseEnvelopeTests
{
	[Test]
	public void SuccessEnvelopeSerializesExpectedJsonShape()
	{
		var factory = new CliResponseFactory(() => new DateTimeOffset(2026, 5, 8, 12, 0, 0, TimeSpan.Zero));
		var response = factory.Success(
			"tree",
			new TargetInfo(123, "App", "Main", "x64", "dotnet", true),
			new { nodeCount = 2 });
		var output = new StringWriter();

		new CliOutput(output).Write(response, CliOutputOptions.Json);

		using var json = JsonDocument.Parse(output.ToString());
		Assert.True(json.RootElement.GetProperty("ok").GetBoolean());
		Assert.AreEqual("tree", json.RootElement.GetProperty("command").GetString());
		Assert.AreEqual("2026-05-08T12:00:00+00:00", json.RootElement.GetProperty("timestampUtc").GetString());
		Assert.AreEqual(123, json.RootElement.GetProperty("target").GetProperty("pid").GetInt32());
		Assert.AreEqual(2, json.RootElement.GetProperty("data").GetProperty("nodeCount").GetInt32());
		Assert.False(json.RootElement.TryGetProperty("error", out _));
	}

	[Test]
	public void ErrorEnvelopeSerializesExpectedJsonShape()
	{
		var factory = new CliResponseFactory(() => new DateTimeOffset(2026, 5, 8, 12, 0, 0, TimeSpan.Zero));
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
		var response = new CliResponseFactory(() => DateTimeOffset.UnixEpoch).Success("ping", null, new { ok = true });
		var output = new StringWriter();

		new CliOutput(output).Write(response, new CliOutputOptions("json", true));

		StringAssert.Contains(Environment.NewLine, output.ToString());
		StringAssert.Contains("  \"ok\"", output.ToString());
	}

	[Test]
	public void TextOutputWritesCompactSuccessLine()
	{
		var response = new CliResponseFactory(() => DateTimeOffset.UnixEpoch).Success("tree", null, new { nodeCount = 2 });
		var output = new StringWriter();

		new CliOutput(output).Write(response, new CliOutputOptions("text", false));

		Assert.AreEqual($"OK tree{Environment.NewLine}", output.ToString());
	}

	[Test]
	public void TextOutputWritesCompactErrorLine()
	{
		var response = new CliResponseFactory(() => DateTimeOffset.UnixEpoch).Error("find", new CliError("no-match", "No matching node was found."));
		var output = new StringWriter();

		new CliOutput(output).Write(response, new CliOutputOptions("text", false));

		Assert.AreEqual($"ERROR find no-match: No matching node was found.{Environment.NewLine}", output.ToString());
	}

	[Test]
	public void DiagnosticsAreIncludedInJsonAndWrittenToError()
	{
		var response = new CliResponseFactory(() => DateTimeOffset.UnixEpoch).Success(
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
