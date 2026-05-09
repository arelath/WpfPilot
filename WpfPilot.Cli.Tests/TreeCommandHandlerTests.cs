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
public sealed class TreeCommandHandlerTests
{
	[Test]
	public void TreeRequestsSnapshotAndWritesShapedEnvelope()
	{
		var definition = CliRootCommand.Create();
		var session = new FakeSession(CreateSnapshot());
		var output = new StringWriter();

		var exitCode = new TreeCommandHandler(
				definition.Options,
				definition.TreeOptions,
				sessionFactory: FakeSessionFactory.Returning(session),
				output: output,
				responseFactory: new CliResponseFactory(() => DateTimeOffset.UnixEpoch))
			.Invoke(Parse(definition.Root, "tree --pid 123 --shape flat --max-depth 1 --limit 10 --props Name,Text --no-inject"));

		Assert.AreEqual(0, exitCode);
		Assert.AreEqual("GetVisualTreeCommand", session.LastCommand!["Kind"]);
		Assert.AreEqual(true, session.LastCommand["AsSnapshot"]);
		Assert.AreEqual(10000, session.LastCommand["TimeoutMs"]);
		CollectionAssert.AreEquivalent(new[] { "Name", "Text", "IsVisible" }, (IReadOnlyList<string>) session.LastCommand["PropNames"]);

		using var json = JsonDocument.Parse(output.ToString(), new JsonDocumentOptions { MaxDepth = 1_024 });
		Assert.True(json.RootElement.GetProperty("ok").GetBoolean());
		Assert.AreEqual("tree", json.RootElement.GetProperty("command").GetString());
		Assert.AreEqual(123, json.RootElement.GetProperty("target").GetProperty("pid").GetInt32());
		Assert.AreEqual("flat", json.RootElement.GetProperty("data").GetProperty("shape").GetString());
		Assert.AreEqual(2, json.RootElement.GetProperty("data").GetProperty("returnedCount").GetInt32());
		Assert.AreEqual("root", json.RootElement.GetProperty("data").GetProperty("nodes")[0].GetProperty("targetId").GetString());
		Assert.AreEqual("Main", json.RootElement.GetProperty("data").GetProperty("nodes")[0].GetProperty("properties").GetProperty("Name").GetString());
		Assert.False(json.RootElement.GetProperty("data").GetProperty("nodes")[0].TryGetProperty("path", out var path) && !string.IsNullOrEmpty(path.GetString()));
	}

	[Test]
	public void TreeAcceptsLegacyNodeListResponse()
	{
		var definition = CliRootCommand.Create();
		var session = new FakeSession(CreateLegacyNodes());
		var output = new StringWriter();

		var exitCode = new TreeCommandHandler(
				definition.Options,
				definition.TreeOptions,
				sessionFactory: FakeSessionFactory.Returning(session),
				output: output,
				responseFactory: new CliResponseFactory(() => DateTimeOffset.UnixEpoch))
			.Invoke(Parse(definition.Root, "tree --pid 123 --shape flat --props Name"));

		Assert.AreEqual(0, exitCode);
		using var json = JsonDocument.Parse(output.ToString(), new JsonDocumentOptions { MaxDepth = 1_024 });
		Assert.True(json.RootElement.GetProperty("ok").GetBoolean());
		Assert.AreEqual(3, json.RootElement.GetProperty("data").GetProperty("nodeCount").GetInt32());
		Assert.AreEqual("root", json.RootElement.GetProperty("data").GetProperty("rootIds")[0].GetString());
		Assert.AreEqual("save", json.RootElement.GetProperty("data").GetProperty("nodes")[2].GetProperty("targetId").GetString());
		CollectionAssert.AreEquivalent(new[] { "Name", "IsVisible" }, (IReadOnlyList<string>) session.LastCommand!["PropNames"]);
	}

	[Test]
	public void TreeSupportsRootIncludePathDefaultPropsAndNoProps()
	{
		var definition = CliRootCommand.Create();
		var session = new FakeSession(CreateSnapshot());
		var output = new StringWriter();

		var exitCode = new TreeCommandHandler(
				definition.Options,
				definition.TreeOptions,
				sessionFactory: FakeSessionFactory.Returning(session),
				output: output,
				responseFactory: new CliResponseFactory(() => DateTimeOffset.UnixEpoch))
			.Invoke(Parse(definition.Root, "tree --pid 123 --root panel --max-depth 1 --props default --include-path"));

		Assert.AreEqual(0, exitCode);
		using var json = JsonDocument.Parse(output.ToString(), new JsonDocumentOptions { MaxDepth = 1_024 });
		var data = json.RootElement.GetProperty("data");
		Assert.AreEqual(new[] { "panel" }, ToStrings(data.GetProperty("rootIds")));
		Assert.AreEqual(2, data.GetProperty("returnedCount").GetInt32());
		Assert.AreEqual("panel", data.GetProperty("nodes")[0].GetProperty("targetId").GetString());
		Assert.AreEqual(0, data.GetProperty("nodes")[0].GetProperty("depth").GetInt32());
		Assert.AreEqual("/Window[0]/StackPanel[0]", data.GetProperty("nodes")[0].GetProperty("path").GetString());
		Assert.True(data.GetProperty("nodes")[0].GetProperty("properties").TryGetProperty("IsVisible", out _));

		var noneOutput = new StringWriter();
		var noneSession = new FakeSession(CreateSnapshot());
		var noneExitCode = new TreeCommandHandler(
				definition.Options,
				definition.TreeOptions,
				sessionFactory: FakeSessionFactory.Returning(noneSession),
				output: noneOutput,
				responseFactory: new CliResponseFactory(() => DateTimeOffset.UnixEpoch))
			.Invoke(Parse(definition.Root, "tree --pid 123 --props none"));

		Assert.AreEqual(0, noneExitCode);
		CollectionAssert.AreEquivalent(new[] { "IsVisible" }, (IReadOnlyList<string>) noneSession.LastCommand!["PropNames"]);
		using var noneJson = JsonDocument.Parse(noneOutput.ToString());
		Assert.False(noneJson.RootElement.GetProperty("data").GetProperty("nodes")[0].TryGetProperty("properties", out _));
	}

	[Test]
	public void TreeRootAcceptsShortGuidTargetIdSuffix()
	{
		const string targetId = "11111111-2222-3333-4444-555566667777";
		var definition = CliRootCommand.Create();
		var output = new StringWriter();

		var exitCode = new TreeCommandHandler(
				definition.Options,
				definition.TreeOptions,
				sessionFactory: FakeSessionFactory.Returning(new FakeSession(CreateGuidSnapshot(targetId))),
				output: output,
				responseFactory: new CliResponseFactory(() => DateTimeOffset.UnixEpoch))
			.Invoke(Parse(definition.Root, "tree --pid 123 --root 66667777 --props Name"));

		Assert.AreEqual(0, exitCode);
		using var json = JsonDocument.Parse(output.ToString(), new JsonDocumentOptions { MaxDepth = 1_024 });
		var data = json.RootElement.GetProperty("data");
		Assert.AreEqual(new[] { "66667777" }, ToStrings(data.GetProperty("rootIds")));
		Assert.AreEqual("66667777", data.GetProperty("nodes")[0].GetProperty("targetId").GetString());
	}

	[Test]
	public void TreeCanFilterByTypeNames()
	{
		var definition = CliRootCommand.Create();
		var output = new StringWriter();

		var exitCode = new TreeCommandHandler(
				definition.Options,
				definition.TreeOptions,
				sessionFactory: FakeSessionFactory.Returning(new FakeSession(CreateSnapshot())),
				output: output,
				responseFactory: new CliResponseFactory(() => DateTimeOffset.UnixEpoch))
			.Invoke(Parse(definition.Root, "tree --pid 123 --include-hidden --type-names Button,TextBlock"));

		Assert.AreEqual(0, exitCode);
		using var json = JsonDocument.Parse(output.ToString());
		var nodes = json.RootElement.GetProperty("data").GetProperty("nodes").EnumerateArray().ToArray();
		Assert.AreEqual(1, nodes.Length);
		Assert.AreEqual("save", nodes[0].GetProperty("targetId").GetString());
		Assert.AreEqual("Button", nodes[0].GetProperty("typeName").GetString());
	}

	[Test]
	public void NestedTreeSerializesBeyondDefaultJsonDepth()
	{
		var definition = CliRootCommand.Create();
		var output = new StringWriter();
		var depth = 80;

		var exitCode = new TreeCommandHandler(
				definition.Options,
				definition.TreeOptions,
				sessionFactory: FakeSessionFactory.Returning(new FakeSession(CreateDeepSnapshot(depth))),
				output: output,
				responseFactory: new CliResponseFactory(() => DateTimeOffset.UnixEpoch))
			.Invoke(Parse(definition.Root, "tree --pid 123 --shape nested --include-hidden --props Name"));

		Assert.AreEqual(0, exitCode);
		using var json = JsonDocument.Parse(output.ToString(), new JsonDocumentOptions { MaxDepth = 1_024 });
		var node = json.RootElement.GetProperty("data").GetProperty("roots")[0];
		for (var index = 1; index < depth; index++)
			node = node.GetProperty("children")[0];

		Assert.AreEqual($"node-{depth - 1}", node.GetProperty("targetId").GetString());
	}

	[Test]
	public void TreeReturnsStaleTargetWhenRootIsMissing()
	{
		var definition = CliRootCommand.Create();
		var output = new StringWriter();

		var exitCode = new TreeCommandHandler(
				definition.Options,
				definition.TreeOptions,
				sessionFactory: FakeSessionFactory.Returning(new FakeSession(CreateSnapshot())),
				output: output,
				responseFactory: new CliResponseFactory(() => DateTimeOffset.UnixEpoch))
			.Invoke(Parse(definition.Root, "tree --pid 123 --root missing"));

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
				new VisualTreeNodeDto(
					"root",
					"Window",
					null,
					new[] { "panel" },
					new Dictionary<string, object?>
					{
						["Name"] = "Main",
						["IsVisible"] = true,
					}),
				new VisualTreeNodeDto(
					"panel",
					"StackPanel",
					"root",
					new[] { "save" },
					new Dictionary<string, object?>
					{
						["Name"] = "Panel",
						["IsVisible"] = true,
					}),
				new VisualTreeNodeDto(
					"save",
					"Button",
					"panel",
					new string[0],
					new Dictionary<string, object?>
					{
						["Name"] = "SaveButton",
						["Text"] = "Save",
						["IsVisible"] = true,
					}),
			},
			new[] { "Name", "Text", "IsVisible" },
			new Dictionary<string, object?>());
	}

	private static VisualTreeSnapshot CreateDeepSnapshot(int depth)
	{
		var nodes = new List<VisualTreeNodeDto>();
		for (var index = 0; index < depth; index++)
		{
			var targetId = $"node-{index}";
			var parentId = index == 0 ? null : $"node-{index - 1}";
			var childIds = index == depth - 1 ? Array.Empty<string>() : new[] { $"node-{index + 1}" };
			nodes.Add(new VisualTreeNodeDto(
				targetId,
				"Panel",
				parentId,
				childIds,
				new Dictionary<string, object?>
				{
					["Name"] = targetId,
					["IsVisible"] = true,
				}));
		}

		return new VisualTreeSnapshot(
			new[] { "node-0" },
			nodes,
			new[] { "Name", "IsVisible" },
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

	private static IReadOnlyList<Dictionary<string, object?>> CreateLegacyNodes()
	{
		return new[]
		{
			new Dictionary<string, object?>
			{
				["TargetId"] = "root",
				["TypeName"] = "Window",
				["ParentId"] = null,
				["ChildIds"] = new[] { "panel" },
				["Properties"] = new Dictionary<string, object?>
				{
					["Name"] = "Main",
					["IsVisible"] = true,
				},
			},
			new Dictionary<string, object?>
			{
				["TargetId"] = "panel",
				["TypeName"] = "StackPanel",
				["ParentId"] = "root",
				["ChildIds"] = new[] { "save" },
				["Properties"] = new Dictionary<string, object?>
				{
					["Name"] = "Panel",
					["IsVisible"] = true,
				},
			},
			new Dictionary<string, object?>
			{
				["TargetId"] = "save",
				["TypeName"] = "Button",
				["ParentId"] = "panel",
				["ChildIds"] = Array.Empty<string>(),
				["Properties"] = new Dictionary<string, object?>
				{
					["Name"] = "SaveButton",
					["IsVisible"] = true,
				},
			},
		};
	}

	private static IReadOnlyList<string> ToStrings(JsonElement array)
	{
		var result = new List<string>();
		foreach (var value in array.EnumerateArray())
			result.Add(value.GetString()!);

		return result;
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
