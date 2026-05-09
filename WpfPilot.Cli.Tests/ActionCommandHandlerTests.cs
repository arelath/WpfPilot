namespace WpfPilot.Cli.Tests;

using System;
using System.Collections.Generic;
using System.CommandLine;
using System.IO;
using System.Linq;
using System.Text.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using WpfPilot.Cli.Commands;
using WpfPilot.Cli.Connection;
using WpfPilot.Cli.Output;
using WpfPilot.Cli.Targeting;
using WpfPilot.Interop;

[TestFixture]
public sealed class ActionCommandHandlerTests
{
	[Test]
	public void ClickFocusAndTypeSendExpectedPayloadCommands()
	{
		AssertAction("click --pid 123 --target-id save --button Right", "ClickCommand", command => Assert.AreEqual("Right", command["MouseButton"]));
		AssertAction("focus --pid 123 --target-id save", "FocusCommand", _ => { });
		AssertAction("type --pid 123 --target-id save --text hello --clear-first", "TypeTextCommand", command =>
		{
			Assert.AreEqual("hello", command["Text"]);
			Assert.AreEqual(true, command["ClearFirst"]);
		});
	}

	[Test]
	public void TypeWithoutElementSelectorSendsPhysicalTypingCommand()
	{
		var definition = CliRootCommand.Create();
		var session = new FakeSession(new Dictionary<string, object> { ["Success"] = true });
		var output = new StringWriter();

		var exitCode = new TypeCommandHandler(
				definition.Options,
				definition.TypeOptions,
				sessionFactory: FakeSessionFactory.Returning(session),
				output: output,
				responseFactory: FixedTime())
			.Invoke(Parse(definition.Root, "type --pid 123 --text hello"));

		Assert.AreEqual(0, exitCode, output.ToString());
		Assert.AreEqual(1, session.Commands.Count);
		Assert.AreEqual("TypeTextCommand", session.Commands[0]["Kind"]);
		Assert.AreEqual("hello", session.Commands[0]["Text"]);
		Assert.AreEqual(false, session.Commands[0]["ClearFirst"]);
		Assert.False(session.Commands[0].ContainsKey("TargetId"));
	}

	[Test]
	public void ActionCommandsResolveSelectorTargets()
	{
		AssertAction("click --pid 123 --name SaveButton --button right", "ClickCommand", command =>
		{
			Assert.AreEqual("save", command["TargetId"]);
			Assert.AreEqual("Right", command["MouseButton"]);
		});
		AssertAction("focus --pid 123 --name SaveButton", "FocusCommand", command => Assert.AreEqual("save", command["TargetId"]));
		AssertAction("type --pid 123 --name SaveButton --text hello", "TypeTextCommand", command => Assert.AreEqual("save", command["TargetId"]));
		AssertAction("set --pid 123 --name SaveButton --property IsEnabled --value false", "SetPropertyCommand", command =>
		{
			Assert.AreEqual("save", command["TargetId"]);
			Assert.AreEqual("IsEnabled", command["PropertyName"]);
			Assert.AreEqual(false, command["PropertyValue"]);
		});
		AssertAction("raise --pid 123 --name SaveButton --event Click", "KnownRoutedEventCommand", command =>
		{
			Assert.AreEqual("save", command["TargetId"]);
			Assert.AreEqual("Click", command["EventName"]);
		});
		AssertAction("invoke --pid 123 --name SaveButton --operation Focus", "KnownOperationCommand", command =>
		{
			Assert.AreEqual("save", command["TargetId"]);
			Assert.AreEqual("Focus", command["Operation"]);
		});
	}

	[Test]
	public void ActionCommandsAcceptShortGuidTargetIdSuffix()
	{
		const string targetId = "11111111-2222-3333-4444-555566667777";
		var definition = CliRootCommand.Create();
		var session = new FakeSession(CreateGuidSnapshot(targetId), new Dictionary<string, object> { ["Success"] = true });
		var output = new StringWriter();

		var exitCode = new ClickCommandHandler(
				definition.Options,
				definition.ClickOptions,
				sessionFactory: FakeSessionFactory.Returning(session),
				output: output,
				responseFactory: FixedTime())
			.Invoke(Parse(definition.Root, "click --pid 123 --target-id 66667777"));

		Assert.AreEqual(0, exitCode, output.ToString());
		Assert.AreEqual("GetVisualTreeCommand", session.Commands[0]["Kind"]);
		Assert.AreEqual("ClickCommand", session.Commands[1]["Kind"]);
		Assert.AreEqual(targetId, session.Commands[1]["TargetId"]);

		using var json = JsonDocument.Parse(output.ToString());
		Assert.AreEqual("66667777", json.RootElement.GetProperty("data").GetProperty("resolvedTarget").GetProperty("targetId").GetString());
	}

	[Test]
	public void ClickDoubleUsesKnownRoutedEventCommand()
	{
		AssertAction("click --pid 123 --target-id save --double", "KnownRoutedEventCommand", command =>
		{
			Assert.AreEqual("save", command["TargetId"]);
			Assert.AreEqual("MouseDoubleClick", command["EventName"]);
		});
	}

	[Test]
	public void ActionAfterTargetFetchesSnapshot()
	{
		var definition = CliRootCommand.Create();
		var session = new FakeSession(CreateSnapshot(), new Dictionary<string, object> { ["Success"] = true }, CreateSnapshot("after"));
		var output = new StringWriter();

		var exitCode = new ClickCommandHandler(
				definition.Options,
				definition.ClickOptions,
				sessionFactory: FakeSessionFactory.Returning(session),
				output: output,
				responseFactory: FixedTime())
			.Invoke(Parse(definition.Root, "click --pid 123 --target-id save --after target"));

		Assert.AreEqual(0, exitCode, output.ToString());
		Assert.AreEqual("GetVisualTreeCommand", session.Commands[0]["Kind"]);
		Assert.AreEqual("ClickCommand", session.Commands[1]["Kind"]);
		Assert.AreEqual("GetVisualTreeCommand", session.Commands[2]["Kind"]);

		using var json = JsonDocument.Parse(output.ToString());
		var data = json.RootElement.GetProperty("data");
		Assert.AreEqual("save", data.GetProperty("resolvedTarget").GetProperty("targetId").GetString());
		Assert.AreEqual("after", data.GetProperty("afterSnapshot").GetProperty("node").GetProperty("properties").GetProperty("Text").GetString());
	}

	[Test]
	public void TargetSideActionErrorsStayParseableJson()
	{
		var definition = CliRootCommand.Create();
		var session = new FakeSession(CreateSnapshot(), new CliAppSessionException("protocol-error", "target-side failure"));
		var output = new StringWriter();
		var error = new StringWriter();

		var exitCode = new ClickCommandHandler(
				definition.Options,
				definition.ClickOptions,
				sessionFactory: FakeSessionFactory.Returning(session),
				output: output,
				error: error,
				responseFactory: FixedTime())
			.Invoke(Parse(definition.Root, "click --pid 123 --target-id save"));

		Assert.AreEqual(5, exitCode);
		Assert.AreEqual(string.Empty, error.ToString());
		using var json = JsonDocument.Parse(output.ToString());
		Assert.False(json.RootElement.GetProperty("ok").GetBoolean());
		Assert.AreEqual("protocol-error", json.RootElement.GetProperty("error").GetProperty("code").GetString());
		StringAssert.Contains("target-side failure", json.RootElement.GetProperty("error").GetProperty("message").GetString());
	}

	[Test]
	public void DeniesUnknownRoutedEventsAndOperationsAsStableJson()
	{
		var definition = CliRootCommand.Create();
		var routedEventSession = new FakeSession(CreateSnapshot(), new CliAppSessionException("protocol-error", "Event `Loaded` is not allow-listed."));
		var operationSession = new FakeSession(CreateSnapshot(), new CliAppSessionException("protocol-error", "Operation `Delete` is not allow-listed."));
		var raiseOutput = new StringWriter();
		var invokeOutput = new StringWriter();

		var raiseExit = new RaiseCommandHandler(
				definition.Options,
				definition.RaiseOptions,
				sessionFactory: FakeSessionFactory.Returning(routedEventSession),
				output: raiseOutput,
				responseFactory: FixedTime())
			.Invoke(Parse(definition.Root, "raise --pid 123 --target-id save --event Loaded"));
		var invokeExit = new InvokeCommandHandler(
				definition.Options,
				definition.InvokeOptions,
				sessionFactory: FakeSessionFactory.Returning(operationSession),
				output: invokeOutput,
				responseFactory: FixedTime())
			.Invoke(Parse(definition.Root, "invoke --pid 123 --target-id save --operation Delete"));

		Assert.AreEqual(5, raiseExit);
		Assert.AreEqual(5, invokeExit);
		using var raiseJson = JsonDocument.Parse(raiseOutput.ToString());
		using var invokeJson = JsonDocument.Parse(invokeOutput.ToString());
		Assert.AreEqual("protocol-error", raiseJson.RootElement.GetProperty("error").GetProperty("code").GetString());
		Assert.AreEqual("protocol-error", invokeJson.RootElement.GetProperty("error").GetProperty("code").GetString());
	}

	[Test]
	public void InvokeCodeWithAllowSendsParsedArbitraryPayload()
	{
		var definition = CliRootCommand.Create();
		var session = new FakeSession(CreateSnapshot(), new Dictionary<string, object> { ["Value"] = "ok" });
		var output = new StringWriter();
		const string payload = "{\"Type\":\"p:Eval\",\"ExpressionJson\":\"expr\"}";

		var exitCode = new InvokeCommandHandler(
				definition.Options,
				definition.InvokeOptions,
				sessionFactory: FakeSessionFactory.Returning(session),
				output: output,
				responseFactory: FixedTime())
			.Invoke(Parse(definition.Root, new[] { "invoke", "--pid", "123", "--target-id", "save", "--code", payload, "--allow-arbitrary-invoke" }));

		Assert.AreEqual(0, exitCode, output.ToString());
		Assert.AreEqual("GetVisualTreeCommand", session.Commands[0]["Kind"]);
		Assert.AreEqual("InvokeCommand", session.Commands[1]["Kind"]);
		Assert.AreEqual("save", session.Commands[1]["TargetId"]);
		var code = (JObject) session.Commands[1]["Code"];
		Assert.AreEqual("p:Eval", code["Type"]!.Value<string>());
		Assert.AreEqual("expr", code["ExpressionJson"]!.Value<string>());
	}

	[Test]
	public void InvokeCodeRejectsInvalidJsonPayload()
	{
		var definition = CliRootCommand.Create();
		var session = new FakeSession(CreateSnapshot());
		var output = new StringWriter();

		var exitCode = new InvokeCommandHandler(
				definition.Options,
				definition.InvokeOptions,
				sessionFactory: FakeSessionFactory.Returning(session),
				output: output,
				responseFactory: FixedTime())
			.Invoke(Parse(definition.Root, new[] { "invoke", "--pid", "123", "--target-id", "save", "--code", "not-a-delegate", "--allow-arbitrary-invoke" }));

		Assert.AreEqual(1, exitCode);
		Assert.AreEqual(0, session.Commands.Count);
		using var json = JsonDocument.Parse(output.ToString());
		Assert.AreEqual("invalid-arguments", json.RootElement.GetProperty("error").GetProperty("code").GetString());
	}

	[Test]
	public void KeySendsExpectedPayloadCommand()
	{
		var definition = CliRootCommand.Create();
		var session = new FakeSession(new Dictionary<string, object> { ["Success"] = true });
		var output = new StringWriter();

		var exitCode = new KeyCommandHandler(
				definition.Options,
				definition.KeyOptions,
				sessionFactory: FakeSessionFactory.Returning(session),
				output: output,
				responseFactory: new CliResponseFactory(() => DateTimeOffset.UnixEpoch))
			.Invoke(Parse(definition.Root, "key --pid 123 --keys LeftCtrl,A"));

		Assert.AreEqual(0, exitCode, output.ToString());
		Assert.AreEqual("KeyPressCommand", session.Commands[0]["Kind"]);
		Assert.AreEqual("LeftCtrl,A", session.Commands[0]["Keys"]);
		Assert.AreEqual(50, session.Commands[0]["DelayMs"]);
		using var json = JsonDocument.Parse(output.ToString());
		Assert.AreEqual("key", json.RootElement.GetProperty("data").GetProperty("action").GetString());
	}

	private static void AssertAction(string commandLine, string expectedKind, Action<IReadOnlyDictionary<string, object>> assertCommand)
	{
		var definition = CliRootCommand.Create();
		var session = new FakeSession(CreateSnapshot(), new Dictionary<string, object> { ["Success"] = true });
		var output = new StringWriter();

		var exitCode = commandLine.Split(' ')[0] switch
		{
			"click" => new ClickCommandHandler(definition.Options, definition.ClickOptions, sessionFactory: FakeSessionFactory.Returning(session), output: output, responseFactory: FixedTime()).Invoke(Parse(definition.Root, commandLine)),
			"focus" => new FocusCommandHandler(definition.Options, definition.FocusOptions, sessionFactory: FakeSessionFactory.Returning(session), output: output, responseFactory: FixedTime()).Invoke(Parse(definition.Root, commandLine)),
			"type" => new TypeCommandHandler(definition.Options, definition.TypeOptions, sessionFactory: FakeSessionFactory.Returning(session), output: output, responseFactory: FixedTime()).Invoke(Parse(definition.Root, commandLine)),
			"set" => new SetCommandHandler(definition.Options, definition.SetOptions, sessionFactory: FakeSessionFactory.Returning(session), output: output, responseFactory: FixedTime()).Invoke(Parse(definition.Root, commandLine)),
			"raise" => new RaiseCommandHandler(definition.Options, definition.RaiseOptions, sessionFactory: FakeSessionFactory.Returning(session), output: output, responseFactory: FixedTime()).Invoke(Parse(definition.Root, commandLine)),
			"invoke" => new InvokeCommandHandler(definition.Options, definition.InvokeOptions, sessionFactory: FakeSessionFactory.Returning(session), output: output, responseFactory: FixedTime()).Invoke(Parse(definition.Root, commandLine)),
			_ => throw new InvalidOperationException(commandLine),
		};

		Assert.AreEqual(0, exitCode, output.ToString());
		Assert.AreEqual("GetVisualTreeCommand", session.Commands[0]["Kind"]);
		Assert.AreEqual(expectedKind, session.Commands[1]["Kind"]);
		Assert.AreEqual("save", session.Commands[1]["TargetId"]);
		assertCommand(session.Commands[1]);
	}

	private static ParseResult Parse(RootCommand root, string commandLine)
	{
		var result = root.Parse(commandLine, new ParserConfiguration());
		Assert.IsEmpty(result.Errors);
		return result;
	}

	private static ParseResult Parse(RootCommand root, string[] args)
	{
		var result = root.Parse(args, new ParserConfiguration());
		Assert.IsEmpty(result.Errors);
		return result;
	}

	private static CliResponseFactory FixedTime()
	{
		return new CliResponseFactory(() => DateTimeOffset.UnixEpoch);
	}

	private static VisualTreeSnapshot CreateSnapshot(string textValue = "Hello")
	{
		return new VisualTreeSnapshot(
			new[] { "root" },
			new[]
			{
				new VisualTreeNodeDto("root", "Window", null, new[] { "save" }, new Dictionary<string, object?> { ["Name"] = "Main", ["IsVisible"] = true }),
				new VisualTreeNodeDto("save", "Button", "root", new string[0], new Dictionary<string, object?> { ["Name"] = "SaveButton", ["Text"] = textValue, ["IsVisible"] = true, ["IsEnabled"] = true }),
			},
			new[] { "Name", "Text", "IsVisible", "IsEnabled" },
			new Dictionary<string, object?>());
	}

	private static VisualTreeSnapshot CreateGuidSnapshot(string targetId)
	{
		return new VisualTreeSnapshot(
			new[] { "root" },
			new[]
			{
				new VisualTreeNodeDto("root", "Window", null, new[] { targetId }, new Dictionary<string, object?> { ["Name"] = "Main", ["IsVisible"] = true }),
				new VisualTreeNodeDto(targetId, "Button", "root", new string[0], new Dictionary<string, object?> { ["Name"] = "SaveButton", ["IsVisible"] = true, ["IsEnabled"] = true }),
			},
			new[] { "Name", "IsVisible", "IsEnabled" },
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
		private readonly Queue<object> responses;

		public FakeSession(params object[] responses)
		{
			this.responses = new Queue<object>(responses);
		}

		public void Dispose()
		{
		}

		public dynamic Send(IReadOnlyDictionary<string, object> command, int timeoutMs)
		{
			Commands.Add(command);
			var response = responses.Dequeue();
			if (response is Exception exception)
				throw exception;

			return response;
		}

		public TargetInfo Target { get; } = new(123, "Example", "Main", "x64", "Example.exe", true);
		public string PipeName { get; } = "wpfpilot-cli-v1-pid-123";
		public dynamic Hello { get; } = new { IsReusable = true };
		public bool IsReusable { get; } = true;
		public List<IReadOnlyDictionary<string, object>> Commands { get; } = new();
	}
}
