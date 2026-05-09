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
public sealed class NodePropsSelectorsCommandHandlerTests
{
	[Test]
	public void NodeWritesRequestedRelatedNodes()
	{
		var definition = CliRootCommand.Create();
		var output = new StringWriter();
		var session = new FakeSession(CreateSnapshot());

		var exitCode = new NodeCommandHandler(
				definition.Options,
				definition.NodeOptions,
				sessionFactory: FakeSessionFactory.Returning(session),
				output: output,
				responseFactory: new CliResponseFactory(() => DateTimeOffset.UnixEpoch))
			.Invoke(Parse(definition.Root, "node --pid 123 --target-id panel --props Name --ancestors --children --subtree-depth 1"));

		Assert.AreEqual(0, exitCode);
		CollectionAssert.AreEquivalent(new[] { "Name" }, (IReadOnlyList<string>) session.LastCommand!["PropNames"]);
		using var json = JsonDocument.Parse(output.ToString());
		Assert.AreEqual("panel", json.RootElement.GetProperty("data").GetProperty("node").GetProperty("targetId").GetString());
		Assert.AreEqual(1, json.RootElement.GetProperty("data").GetProperty("node").GetProperty("properties").EnumerateObject().Count());
		Assert.AreEqual("root", json.RootElement.GetProperty("data").GetProperty("ancestors")[0].GetProperty("targetId").GetString());
		Assert.AreEqual("save", json.RootElement.GetProperty("data").GetProperty("children")[0].GetProperty("targetId").GetString());
		Assert.AreEqual("save", json.RootElement.GetProperty("data").GetProperty("subtree")[0].GetProperty("targetId").GetString());
	}

	[Test]
	public void NodeAcceptsShortGuidTargetIdSuffix()
	{
		const string targetId = "11111111-2222-3333-4444-555566667777";
		var definition = CliRootCommand.Create();
		var output = new StringWriter();

		var exitCode = new NodeCommandHandler(
				definition.Options,
				definition.NodeOptions,
				sessionFactory: FakeSessionFactory.Returning(new FakeSession(CreateGuidSnapshot(targetId))),
				output: output,
				responseFactory: new CliResponseFactory(() => DateTimeOffset.UnixEpoch))
			.Invoke(Parse(definition.Root, "node --pid 123 --target-id 66667777 --props Name"));

		Assert.AreEqual(0, exitCode);
		using var json = JsonDocument.Parse(output.ToString());
		Assert.AreEqual("66667777", json.RootElement.GetProperty("data").GetProperty("node").GetProperty("targetId").GetString());
	}

	[Test]
	public void NodeSupportsDefaultAndNoProperties()
	{
		var definition = CliRootCommand.Create();
		var noneOutput = new StringWriter();
		var noneSession = new FakeSession(CreateSnapshot());

		var noneExitCode = new NodeCommandHandler(
				definition.Options,
				definition.NodeOptions,
				sessionFactory: FakeSessionFactory.Returning(noneSession),
				output: noneOutput,
				responseFactory: new CliResponseFactory(() => DateTimeOffset.UnixEpoch))
			.Invoke(Parse(definition.Root, "node --pid 123 --target-id save --props none"));

		Assert.AreEqual(0, noneExitCode);
		CollectionAssert.IsEmpty((IReadOnlyList<string>) noneSession.LastCommand!["PropNames"]);
		using var noneJson = JsonDocument.Parse(noneOutput.ToString());
		Assert.False(noneJson.RootElement.GetProperty("data").GetProperty("node").TryGetProperty("properties", out _));

		var defaultSession = new FakeSession(CreateSnapshot());
		var defaultExitCode = new NodeCommandHandler(
				definition.Options,
				definition.NodeOptions,
				sessionFactory: FakeSessionFactory.Returning(defaultSession),
				output: new StringWriter(),
				responseFactory: new CliResponseFactory(() => DateTimeOffset.UnixEpoch))
			.Invoke(Parse(definition.Root, "node --pid 123 --target-id save --props default"));

		Assert.AreEqual(0, defaultExitCode);
		CollectionAssert.Contains((IReadOnlyList<string>) defaultSession.LastCommand!["PropNames"], "AutomationProperties.AutomationId");
	}

	[Test]
	public void PropsWritesSelectedAndMissingProperties()
	{
		var definition = CliRootCommand.Create();
		var output = new StringWriter();

		var exitCode = new PropsCommandHandler(
				definition.Options,
				definition.PropsOptions,
				sessionFactory: FakeSessionFactory.Returning(new FakeSession(CreateSnapshot())),
				output: output,
				responseFactory: new CliResponseFactory(() => DateTimeOffset.UnixEpoch))
			.Invoke(Parse(definition.Root, "props --pid 123 --target-id save --props Name,Missing"));

		Assert.AreEqual(0, exitCode);
		using var json = JsonDocument.Parse(output.ToString());
		Assert.AreEqual("SaveButton", json.RootElement.GetProperty("data").GetProperty("properties").GetProperty("Name").GetString());
		Assert.AreEqual("Missing", json.RootElement.GetProperty("data").GetProperty("missingProperties")[0].GetString());
	}

	[Test]
	public void SelectorsReturnsStaleTargetForMissingNode()
	{
		var definition = CliRootCommand.Create();
		var output = new StringWriter();

		var exitCode = new SelectorsCommandHandler(
				definition.Options,
				definition.SelectorsOptions,
				sessionFactory: FakeSessionFactory.Returning(new FakeSession(CreateSnapshot())),
				output: output,
				responseFactory: new CliResponseFactory(() => DateTimeOffset.UnixEpoch))
			.Invoke(Parse(definition.Root, "selectors --pid 123 --target-id missing"));

		Assert.AreEqual(8, exitCode);
		using var json = JsonDocument.Parse(output.ToString());
		Assert.AreEqual("stale-target", json.RootElement.GetProperty("error").GetProperty("code").GetString());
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
				new VisualTreeNodeDto("root", "Window", null, new[] { "panel" }, new Dictionary<string, object?> { ["Name"] = "Main", ["IsVisible"] = true }),
				new VisualTreeNodeDto("panel", "StackPanel", "root", new[] { "save" }, new Dictionary<string, object?> { ["Name"] = "Panel", ["IsVisible"] = true }),
				new VisualTreeNodeDto(
					"save",
					"Button",
					"panel",
					new string[0],
					new Dictionary<string, object?>
					{
						["Name"] = "SaveButton",
						["Content"] = "Save",
						["AutomationProperties.AutomationId"] = "save-action",
						["IsVisible"] = true,
					}),
			},
			new[] { "Name", "Content", "AutomationProperties.AutomationId", "IsVisible" },
			new Dictionary<string, object?>());
	}

	private static VisualTreeSnapshot CreateGuidSnapshot(string targetId)
	{
		return new VisualTreeSnapshot(
			new[] { "root" },
			new[]
			{
				new VisualTreeNodeDto("root", "Window", null, new[] { targetId }, new Dictionary<string, object?> { ["Name"] = "Main", ["IsVisible"] = true }),
				new VisualTreeNodeDto(targetId, "Button", "root", Array.Empty<string>(), new Dictionary<string, object?> { ["Name"] = "SaveButton", ["IsVisible"] = true }),
			},
			new[] { "Name", "IsVisible" },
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
