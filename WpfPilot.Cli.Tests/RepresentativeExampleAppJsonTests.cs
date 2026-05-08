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
public sealed class RepresentativeExampleAppJsonTests
{
	[Test]
	public void ReadOnlyCommandsReturnStableRepresentativeJson()
	{
		AssertCommandJson(
			"tree --pid 123 --props Name,Content,IsVisible",
			(definition, output, factory) => new TreeCommandHandler(definition.Options, definition.TreeOptions, sessionFactory: factory, output: output, responseFactory: FixedTime()).Invoke(Parse(definition.Root, "tree --pid 123 --props Name,Content,IsVisible")),
			json =>
			{
				Assert.AreEqual("tree", json.RootElement.GetProperty("command").GetString());
				Assert.AreEqual("root", json.RootElement.GetProperty("data").GetProperty("rootIds")[0].GetString());
			});

		AssertCommandJson(
			"find --pid 123 --name SaveButton",
			(definition, output, factory) => new FindCommandHandler(definition.Options, definition.FindOptions, sessionFactory: factory, output: output, responseFactory: FixedTime()).Invoke(Parse(definition.Root, "find --pid 123 --name SaveButton")),
			json =>
			{
				Assert.AreEqual("find", json.RootElement.GetProperty("command").GetString());
				Assert.AreEqual("save", json.RootElement.GetProperty("data").GetProperty("matches")[0].GetProperty("targetId").GetString());
			});

		AssertCommandJson(
			"node --pid 123 --target-id save --ancestors",
			(definition, output, factory) => new NodeCommandHandler(definition.Options, definition.NodeOptions, sessionFactory: factory, output: output, responseFactory: FixedTime()).Invoke(Parse(definition.Root, "node --pid 123 --target-id save --ancestors")),
			json =>
			{
				Assert.AreEqual("node", json.RootElement.GetProperty("command").GetString());
				Assert.AreEqual("save", json.RootElement.GetProperty("data").GetProperty("node").GetProperty("targetId").GetString());
			});

		AssertCommandJson(
			"props --pid 123 --target-id save --props Name,Content",
			(definition, output, factory) => new PropsCommandHandler(definition.Options, definition.PropsOptions, sessionFactory: factory, output: output, responseFactory: FixedTime()).Invoke(Parse(definition.Root, "props --pid 123 --target-id save --props Name,Content")),
			json =>
			{
				Assert.AreEqual("props", json.RootElement.GetProperty("command").GetString());
				Assert.AreEqual("Save", json.RootElement.GetProperty("data").GetProperty("properties").GetProperty("Content").GetString());
			});

		AssertCommandJson(
			"selectors --pid 123 --target-id save",
			(definition, output, factory) => new SelectorsCommandHandler(definition.Options, definition.SelectorsOptions, sessionFactory: factory, output: output, responseFactory: FixedTime()).Invoke(Parse(definition.Root, "selectors --pid 123 --target-id save")),
			json =>
			{
				Assert.AreEqual("selectors", json.RootElement.GetProperty("command").GetString());
				Assert.AreEqual("automation-id", json.RootElement.GetProperty("data").GetProperty("suggestions")[0].GetProperty("kind").GetString());
			});
	}

	private static void AssertCommandJson(
		string commandLine,
		Func<CliRootCommandDefinition, StringWriter, ICliAppSessionFactory, int> invoke,
		Action<JsonDocument> assert)
	{
		var definition = CliRootCommand.Create();
		var output = new StringWriter();
		var exitCode = invoke(definition, output, FakeSessionFactory.Returning(new FakeSession(CreateSnapshot())));

		Assert.AreEqual(0, exitCode, commandLine);
		using var json = JsonDocument.Parse(output.ToString());
		Assert.True(json.RootElement.GetProperty("ok").GetBoolean(), commandLine);
		Assert.AreEqual(123, json.RootElement.GetProperty("target").GetProperty("pid").GetInt32(), commandLine);
		assert(json);
	}

	private static ParseResult Parse(RootCommand root, string commandLine)
	{
		var result = root.Parse(commandLine, new ParserConfiguration());
		Assert.IsEmpty(result.Errors);
		return result;
	}

	private static CliResponseFactory FixedTime()
	{
		return new CliResponseFactory(() => new DateTimeOffset(2026, 5, 8, 12, 0, 0, TimeSpan.Zero));
	}

	private static VisualTreeSnapshot CreateSnapshot()
	{
		return new VisualTreeSnapshot(
			new[] { "root" },
			new[]
			{
				new VisualTreeNodeDto("root", "Window", null, new[] { "save" }, new Dictionary<string, object?> { ["Name"] = "MainWindow", ["IsVisible"] = true }),
				new VisualTreeNodeDto(
					"save",
					"Button",
					"root",
					new string[0],
					new Dictionary<string, object?>
					{
						["Name"] = "SaveButton",
						["Content"] = "Save",
						["AutomationProperties.AutomationId"] = "save-action",
						["IsVisible"] = true,
						["IsEnabled"] = true,
					}),
			},
			new[] { "Name", "Content", "AutomationProperties.AutomationId", "IsVisible", "IsEnabled" },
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
			return Response;
		}

		public TargetInfo Target { get; } = new(123, "WpfPilot.ExampleApp", "MainWindow", "x64", "net8.0-windows", true);
		public string PipeName { get; } = "wpfpilot-cli-v1-pid-123";
		public dynamic Hello { get; } = new { IsReusable = true };
		public bool IsReusable { get; } = true;

		private object Response { get; }
	}
}
