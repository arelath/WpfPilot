namespace WpfPilot.Cli.Tests;

using System;
using System.Collections.Generic;
using System.CommandLine;
using System.IO;
using System.Linq;
using System.Text.Json;
using NUnit.Framework;
using WpfPilot.Cli.Commands;
using WpfPilot.Cli.Connection;
using WpfPilot.Cli.Output;
using WpfPilot.Cli.Targeting;
using WpfPilot.Interop;

[TestFixture]
public sealed class FindCommandHandlerTests
{
	[Test]
	public void FindWritesMatchesAndRequestsFilterProperties()
	{
		var definition = CliRootCommand.Create();
		var session = new FakeSession(CreateSnapshot());
		var output = new StringWriter();

		var exitCode = new FindCommandHandler(
				definition.Options,
				definition.FindOptions,
				sessionFactory: FakeSessionFactory.Returning(session),
				output: output,
				responseFactory: new CliResponseFactory(() => DateTimeOffset.UnixEpoch))
			.Invoke(Parse(definition.Root, "find --pid 123 --type Button --prop Role=Primary --contains Content=av --limit 5 --include path --no-inject"));

		Assert.AreEqual(0, exitCode);
		Assert.AreEqual("GetVisualTreeCommand", session.LastCommand!["Kind"]);
		CollectionAssert.Contains((IReadOnlyList<string>) session.LastCommand["PropNames"], "Role");
		CollectionAssert.Contains((IReadOnlyList<string>) session.LastCommand["PropNames"], "Content");

		using var json = JsonDocument.Parse(output.ToString());
		Assert.True(json.RootElement.GetProperty("ok").GetBoolean());
		Assert.AreEqual(1, json.RootElement.GetProperty("data").GetProperty("count").GetInt32());
		Assert.AreEqual("save", json.RootElement.GetProperty("data").GetProperty("matches")[0].GetProperty("targetId").GetString());
		Assert.False(json.RootElement.GetProperty("data").GetProperty("matches")[0].TryGetProperty("properties", out var properties) && properties.EnumerateObject().MoveNext());
	}

	[Test]
	public void FindRequireMatchReturnsNoMatchError()
	{
		var definition = CliRootCommand.Create();
		var output = new StringWriter();

		var exitCode = new FindCommandHandler(
				definition.Options,
				definition.FindOptions,
				sessionFactory: FakeSessionFactory.Returning(new FakeSession(CreateSnapshot())),
				output: output,
				responseFactory: new CliResponseFactory(() => DateTimeOffset.UnixEpoch))
			.Invoke(Parse(definition.Root, "find --pid 123 --name Missing --require-match"));

		Assert.AreEqual(8, exitCode);
		using var json = JsonDocument.Parse(output.ToString());
		Assert.False(json.RootElement.GetProperty("ok").GetBoolean());
		Assert.AreEqual("no-match", json.RootElement.GetProperty("error").GetProperty("code").GetString());
	}

	[Test]
	public void DebugErrorsIncludeDiagnosticsInJsonAndStderr()
	{
		var definition = CliRootCommand.Create();
		var output = new StringWriter();
		var error = new StringWriter();

		var exitCode = new FindCommandHandler(
				definition.Options,
				definition.FindOptions,
				sessionFactory: FakeSessionFactory.Returning(new FakeSession(CreateSnapshot())),
				output: output,
				error: error,
				responseFactory: new CliResponseFactory(() => DateTimeOffset.UnixEpoch))
			.Invoke(Parse(definition.Root, "find --pid 123 --name Missing --require-match --debug"));

		Assert.AreEqual(8, exitCode);
		using var json = JsonDocument.Parse(output.ToString());
		var diagnostics = json.RootElement.GetProperty("diagnostics").EnumerateArray().Select(x => x.GetString()).ToArray();
		CollectionAssert.Contains(diagnostics, "debug command=find");
		CollectionAssert.Contains(diagnostics, "debug errorCode=no-match");
		StringAssert.Contains("debug command=find", error.ToString());
		StringAssert.Contains("debug errorCode=no-match", error.ToString());
	}

	[Test]
	public void FindCanIncludeChildrenAndAncestors()
	{
		var definition = CliRootCommand.Create();
		var childrenOutput = new StringWriter();

		var childrenExitCode = new FindCommandHandler(
				definition.Options,
				definition.FindOptions,
				sessionFactory: FakeSessionFactory.Returning(new FakeSession(CreateSnapshot())),
				output: childrenOutput,
				responseFactory: new CliResponseFactory(() => DateTimeOffset.UnixEpoch))
			.Invoke(Parse(definition.Root, "find --pid 123 --name Main --include path,properties,children"));

		Assert.AreEqual(0, childrenExitCode);
		using var childrenJson = JsonDocument.Parse(childrenOutput.ToString());
		Assert.AreEqual("save", childrenJson.RootElement.GetProperty("data").GetProperty("matches")[0].GetProperty("children")[0].GetProperty("targetId").GetString());

		var ancestorsOutput = new StringWriter();
		var ancestorsExitCode = new FindCommandHandler(
				definition.Options,
				definition.FindOptions,
				sessionFactory: FakeSessionFactory.Returning(new FakeSession(CreateSnapshot())),
				output: ancestorsOutput,
				responseFactory: new CliResponseFactory(() => DateTimeOffset.UnixEpoch))
			.Invoke(Parse(definition.Root, "find --pid 123 --name SaveButton --include ancestors"));

		Assert.AreEqual(0, ancestorsExitCode);
		using var ancestorsJson = JsonDocument.Parse(ancestorsOutput.ToString());
		Assert.AreEqual("root", ancestorsJson.RootElement.GetProperty("data").GetProperty("matches")[0].GetProperty("ancestors")[0].GetProperty("targetId").GetString());
	}

	[Test]
	public void FindUsesSemicolonSeparatedPropertyFilters()
	{
		var definition = CliRootCommand.Create();
		var session = new FakeSession(CreateSnapshot());
		var output = new StringWriter();

		var exitCode = new FindCommandHandler(
				definition.Options,
				definition.FindOptions,
				sessionFactory: FakeSessionFactory.Returning(session),
				output: output,
				responseFactory: new CliResponseFactory(() => DateTimeOffset.UnixEpoch))
			.Invoke(Parse(definition.Root, "find --pid 123 --prop Role=Primary;Content=Save --contains Name=Save;Content=av"));

		Assert.AreEqual(0, exitCode);
		CollectionAssert.Contains((IReadOnlyList<string>) session.LastCommand!["PropNames"], "Role");
		CollectionAssert.Contains((IReadOnlyList<string>) session.LastCommand["PropNames"], "Content");
		CollectionAssert.Contains((IReadOnlyList<string>) session.LastCommand["PropNames"], "Name");

		using var json = JsonDocument.Parse(output.ToString());
		Assert.AreEqual(1, json.RootElement.GetProperty("data").GetProperty("count").GetInt32());
		Assert.AreEqual("save", json.RootElement.GetProperty("data").GetProperty("matches")[0].GetProperty("targetId").GetString());
	}

	private static ParseResult Parse(RootCommand root, string commandLine)
	{
		var result = root.Parse(commandLine, new ParserConfiguration());
		Assert.IsEmpty(result.Errors);
		return result;
	}

	private static VisualTreeSnapshot CreateSnapshot()
	{
		return new VisualTreeSnapshot(
			new[] { "root" },
			new[]
			{
				new VisualTreeNodeDto(
					"root",
					"Window",
					null,
					new[] { "save" },
					new Dictionary<string, object?>
					{
						["Name"] = "Main",
						["IsVisible"] = true,
						["IsEnabled"] = true,
					}),
				new VisualTreeNodeDto(
					"save",
					"Button",
					"root",
					new string[0],
					new Dictionary<string, object?>
					{
						["Name"] = "SaveButton",
						["Content"] = "Save",
						["Role"] = "Primary",
						["IsVisible"] = true,
						["IsEnabled"] = true,
					}),
			},
			new[] { "Name", "Content", "Role", "IsVisible", "IsEnabled" },
			new Dictionary<string, object?>());
	}

	private sealed class FakeSessionFactory : ICliAppSessionFactory
	{
		private FakeSessionFactory(ICliAppSession session)
		{
			Session = session;
		}

		public static FakeSessionFactory Returning(ICliAppSession session)
		{
			return new FakeSessionFactory(session);
		}

		public ICliAppSession Attach(TargetSelector selector, CliAttachOptions options, TargetResolver targetResolver)
		{
			return Session;
		}

		private ICliAppSession Session { get; }
	}

	private sealed class FakeSession : ICliAppSession
	{
		public FakeSession(object response)
		{
			Response = response;
		}

		public void Dispose()
		{
		}

		public dynamic Send(IReadOnlyDictionary<string, object> command, int timeoutMs)
		{
			LastCommand = command;
			return Response;
		}

		public TargetInfo Target { get; } = new(123, "Example", "Main", "x64", "Example.exe", true);
		public string PipeName { get; } = "wpfpilot-cli-v1-pid-123";
		public dynamic Hello { get; } = new { IsReusable = true };
		public bool IsReusable { get; } = true;
		public IReadOnlyDictionary<string, object>? LastCommand { get; private set; }

		private object Response { get; }
	}
}
