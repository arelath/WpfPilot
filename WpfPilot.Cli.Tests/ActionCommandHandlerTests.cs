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
public sealed class ActionCommandHandlerTests
{
	[Test]
	public void ClickFocusAndTypeSendExpectedPayloadCommands()
	{
		AssertAction("click --pid 123 --target-id save --button Right", "ClickCommand", command => Assert.AreEqual("Right", command["MouseButton"]));
		AssertAction("focus --pid 123 --target-id save", "FocusCommand", _ => { });
		AssertAction("type --pid 123 --target-id save --text hello", "TypeTextCommand", command => Assert.AreEqual("hello", command["Text"]));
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

		Assert.AreEqual(0, exitCode);
		Assert.AreEqual("KeyPressCommand", session.Commands[0]["Kind"]);
		CollectionAssert.AreEqual(new[] { "LeftCtrl", "A" }, (string[]) session.Commands[0]["Keys"]);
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
			_ => throw new InvalidOperationException(commandLine),
		};

		Assert.AreEqual(0, exitCode);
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

	private static CliResponseFactory FixedTime()
	{
		return new CliResponseFactory(() => DateTimeOffset.UnixEpoch);
	}

	private static VisualTreeSnapshot CreateSnapshot()
	{
		return new VisualTreeSnapshot(
			new[] { "root" },
			new[]
			{
				new VisualTreeNodeDto("root", "Window", null, new[] { "save" }, new Dictionary<string, object?> { ["Name"] = "Main", ["IsVisible"] = true }),
				new VisualTreeNodeDto("save", "Button", "root", new string[0], new Dictionary<string, object?> { ["Name"] = "SaveButton", ["IsVisible"] = true, ["IsEnabled"] = true }),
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
			return responses.Dequeue();
		}

		public TargetInfo Target { get; } = new(123, "Example", "Main", "x64", "Example.exe", true);
		public string PipeName { get; } = "wpfpilot-cli-v1-pid-123";
		public dynamic Hello { get; } = new { IsReusable = true };
		public bool IsReusable { get; } = true;
		public List<IReadOnlyDictionary<string, object>> Commands { get; } = new();
	}
}
