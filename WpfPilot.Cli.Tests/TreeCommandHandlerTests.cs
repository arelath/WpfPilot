namespace WpfPilot.Cli.Tests;

using System;
using System.Collections.Generic;
using System.CommandLine;
using System.IO;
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

		using var json = JsonDocument.Parse(output.ToString());
		Assert.True(json.RootElement.GetProperty("ok").GetBoolean());
		Assert.AreEqual("tree", json.RootElement.GetProperty("command").GetString());
		Assert.AreEqual(123, json.RootElement.GetProperty("target").GetProperty("pid").GetInt32());
		Assert.AreEqual("flat", json.RootElement.GetProperty("data").GetProperty("shape").GetString());
		Assert.AreEqual(1, json.RootElement.GetProperty("data").GetProperty("returnedCount").GetInt32());
		Assert.AreEqual("root", json.RootElement.GetProperty("data").GetProperty("nodes")[0].GetProperty("targetId").GetString());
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
					new string[0],
					new Dictionary<string, object?>
					{
						["Name"] = "Main",
						["IsVisible"] = true,
					}),
			},
			new[] { "Name", "Text", "IsVisible" },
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
