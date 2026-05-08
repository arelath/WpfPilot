namespace WpfPilot.Cli.Tests;

using System;
using System.Collections.Generic;
using System.CommandLine;
using System.IO;
using System.Linq;
using System.Text.Json;
using NUnit.Framework;
using WpfPilot.AppDriverPayload.Commands;
using WpfPilot.Cli.Commands;
using WpfPilot.Cli.Connection;
using WpfPilot.Cli.Output;
using WpfPilot.Cli.Targeting;
using WpfPilot.Interop;

[TestFixture]
public sealed class CliIntegrationTests
{
	[Test]
	public void AgentWorkflowReturnsStableJsonAndReusesOnePipeIdentity()
	{
		var definition = CliRootCommand.Create();
		var target = new TargetInfo(123, "WpfPilot.ExampleApp", "ExampleApp", "x64", "net8.0-windows", true);
		var targetResolver = new TargetResolver(new FakeProcessSnapshotSource(target));
		var session = new WorkflowSession(target, CreateSnapshot());
		var sessionFactory = new WorkflowSessionFactory(session);
		var commandLines = new[]
		{
			"processes --name WpfPilot.ExampleApp --wpf-only --pipe-id workflow",
			"ping --pid 123 --pipe-id workflow",
			"tree --pid 123 --pipe-id workflow --props Name,Content,IsVisible",
			"find --pid 123 --pipe-id workflow --name HelloWorldButton",
			"node --pid 123 --pipe-id workflow --target-id hello",
			"selectors --pid 123 --pipe-id workflow --target-id hello",
			"click --pid 123 --pipe-id workflow --target-id hello",
			"focus --pid 123 --pipe-id workflow --target-id text",
			"type --pid 123 --pipe-id workflow --target-id text --text typed",
			"key --pid 123 --pipe-id workflow --keys A",
			"set --pid 123 --pipe-id workflow --target-id text --property Text --value typed",
			"raise --pid 123 --pipe-id workflow --target-id hello --event Click",
			"invoke --pid 123 --pipe-id workflow --target-id text --operation Focus",
			"pipe status --pid 123 --pipe-id workflow",
		};

		foreach (var commandLine in commandLines)
		{
			var result = Invoke(definition, commandLine, targetResolver, sessionFactory);
			Assert.AreEqual(0, result.ExitCode, commandLine);
			using var json = JsonDocument.Parse(result.Output);
			Assert.True(json.RootElement.GetProperty("ok").GetBoolean(), commandLine);
			Assert.AreEqual(CommandName(commandLine), json.RootElement.GetProperty("command").GetString(), commandLine);
		}

		Assert.True(sessionFactory.AttachCount >= 1);
		Assert.That(sessionFactory.AttachOptions.Select(x => x.PipeId), Is.All.EqualTo("workflow"));
		Assert.That(session.CommandKinds, Does.Contain(nameof(PingCommand)));
		Assert.That(session.CommandKinds, Does.Contain(nameof(ClickCommand)));
		Assert.That(session.CommandKinds, Does.Contain(nameof(FocusCommand)));
		Assert.That(session.CommandKinds, Does.Contain(nameof(TypeTextCommand)));
		Assert.That(session.CommandKinds, Does.Contain(nameof(KeyPressCommand)));
		Assert.That(session.CommandKinds, Does.Contain(nameof(SetPropertyCommand)));
		Assert.That(session.CommandKinds, Does.Contain(nameof(KnownRoutedEventCommand)));
		Assert.That(session.CommandKinds, Does.Contain(nameof(KnownOperationCommand)));
		Assert.False(session.TargetExited);
	}

	private static CommandResult Invoke(
		CliRootCommandDefinition definition,
		string commandLine,
		TargetResolver targetResolver,
		ICliAppSessionFactory sessionFactory)
	{
		var output = new StringWriter();
		var parseResult = Parse(definition.Root, commandLine);
		var exitCode = CommandName(commandLine) switch
		{
			"processes" => new ProcessesCommandHandler(definition.Options, definition.ProcessesOptions, targetResolver, output: output, responseFactory: FixedTime()).Invoke(parseResult),
			"ping" => new PingCommandHandler(definition.Options, targetResolver, sessionFactory, output, responseFactory: FixedTime()).Invoke(parseResult),
			"tree" => new TreeCommandHandler(definition.Options, definition.TreeOptions, targetResolver, sessionFactory, output: output, responseFactory: FixedTime()).Invoke(parseResult),
			"find" => new FindCommandHandler(definition.Options, definition.FindOptions, targetResolver, sessionFactory, output: output, responseFactory: FixedTime()).Invoke(parseResult),
			"node" => new NodeCommandHandler(definition.Options, definition.NodeOptions, targetResolver, sessionFactory, output: output, responseFactory: FixedTime()).Invoke(parseResult),
			"selectors" => new SelectorsCommandHandler(definition.Options, definition.SelectorsOptions, targetResolver, sessionFactory, output: output, responseFactory: FixedTime()).Invoke(parseResult),
			"click" => new ClickCommandHandler(definition.Options, definition.ClickOptions, targetResolver, sessionFactory, output: output, responseFactory: FixedTime()).Invoke(parseResult),
			"focus" => new FocusCommandHandler(definition.Options, definition.FocusOptions, targetResolver, sessionFactory, output: output, responseFactory: FixedTime()).Invoke(parseResult),
			"type" => new TypeCommandHandler(definition.Options, definition.TypeOptions, targetResolver, sessionFactory, output: output, responseFactory: FixedTime()).Invoke(parseResult),
			"key" => new KeyCommandHandler(definition.Options, definition.KeyOptions, targetResolver, sessionFactory, output: output, responseFactory: FixedTime()).Invoke(parseResult),
			"set" => new SetCommandHandler(definition.Options, definition.SetOptions, targetResolver, sessionFactory, output: output, responseFactory: FixedTime()).Invoke(parseResult),
			"raise" => new RaiseCommandHandler(definition.Options, definition.RaiseOptions, targetResolver, sessionFactory, output: output, responseFactory: FixedTime()).Invoke(parseResult),
			"invoke" => new InvokeCommandHandler(definition.Options, definition.InvokeOptions, targetResolver, sessionFactory, output: output, responseFactory: FixedTime()).Invoke(parseResult),
			"pipe status" => new PipeStatusCommandHandler(definition.Options, targetResolver, sessionFactory, output, responseFactory: FixedTime()).Invoke(parseResult),
			_ => throw new InvalidOperationException($"Unhandled workflow command: {commandLine}"),
		};

		return new CommandResult(exitCode, output.ToString());
	}

	private static string CommandName(string commandLine)
	{
		var parts = commandLine.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
		if (parts[0] == "pipe")
			return "pipe status";

		return parts[0];
	}

	private static ParseResult Parse(RootCommand root, string commandLine)
	{
		var result = root.Parse(commandLine, new ParserConfiguration());
		Assert.IsEmpty(result.Errors, commandLine);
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
				new VisualTreeNodeDto("root", "Window", null, new[] { "hello", "text" }, new Dictionary<string, object?> { ["Name"] = "ExampleApp", ["IsVisible"] = true, ["IsEnabled"] = true }),
				new VisualTreeNodeDto(
					"hello",
					"Button",
					"root",
					new string[0],
					new Dictionary<string, object?>
					{
						["Name"] = "HelloWorldButton",
						["Content"] = "Click here",
						["AutomationProperties.AutomationId"] = "hello-world",
						["IsVisible"] = true,
						["IsEnabled"] = true,
					}),
				new VisualTreeNodeDto(
					"text",
					"TextBox",
					"root",
					new string[0],
					new Dictionary<string, object?>
					{
						["Name"] = "TextBox1",
						["Text"] = "Hello",
						["IsVisible"] = true,
						["IsEnabled"] = true,
					}),
			},
			new[] { "Name", "Content", "Text", "AutomationProperties.AutomationId", "IsVisible", "IsEnabled" },
			new Dictionary<string, object?>());
	}

	private sealed record CommandResult(int ExitCode, string Output);

	private sealed class FakeProcessSnapshotSource : IProcessSnapshotSource
	{
		public FakeProcessSnapshotSource(TargetInfo target)
		{
			Target = target;
		}

		public IReadOnlyList<TargetInfo> GetProcesses()
		{
			return new[] { Target };
		}

		public TargetInfo? GetProcess(int pid)
		{
			return Target.Pid == pid ? Target : null;
		}

		private TargetInfo Target { get; }
	}

	private sealed class WorkflowSessionFactory : ICliAppSessionFactory
	{
		public WorkflowSessionFactory(WorkflowSession session)
		{
			Session = session;
		}

		public ICliAppSession Attach(TargetSelector selector, CliAttachOptions options, TargetResolver targetResolver)
		{
			AttachCount++;
			AttachOptions.Add(options);
			return Session;
		}

		public int AttachCount { get; private set; }
		public List<CliAttachOptions> AttachOptions { get; } = new();

		private WorkflowSession Session { get; }
	}

	private sealed class WorkflowSession : ICliAppSession
	{
		public WorkflowSession(TargetInfo target, VisualTreeSnapshot snapshot)
		{
			Target = target;
			Snapshot = snapshot;
		}

		public void Dispose()
		{
		}

		public dynamic Send(IReadOnlyDictionary<string, object> command, int timeoutMs)
		{
			var kind = command["Kind"].ToString()!;
			CommandKinds.Add(kind);
			return kind switch
			{
				nameof(PingCommand) => new { RootCount = 1, NodeCount = Snapshot.Nodes.Count },
				nameof(GetVisualTreeCommand) => Snapshot,
				nameof(ClickCommand) => new { Success = true },
				nameof(FocusCommand) => new { Success = true },
				nameof(TypeTextCommand) => new { Success = true },
				nameof(KeyPressCommand) => new { Success = true },
				nameof(SetPropertyCommand) => new { Success = true },
				nameof(KnownRoutedEventCommand) => new { Success = true },
				nameof(KnownOperationCommand) => new { Success = true },
				nameof(PipeStatusCommand) => new
				{
					PipeName,
					IsReusable = true,
					IsBusy = false,
					IsSending = false,
					ActiveSubscriptions = new object[0],
					TotalCommandsHandled = CommandKinds.Count,
					IdleMode = "waiting-for-client-or-command",
				},
				_ => throw new InvalidOperationException($"Unexpected command: {kind}"),
			};
		}

		public TargetInfo Target { get; }
		public string PipeName { get; } = "wpfpilot-cli-v1-pid-123-workflow";
		public dynamic Hello { get; } = new { IsReusable = true };
		public bool IsReusable { get; } = true;
		public List<string> CommandKinds { get; } = new();
		public bool TargetExited { get; private set; }

		private VisualTreeSnapshot Snapshot { get; }
	}
}
