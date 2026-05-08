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
public sealed class WaitCommandHandlerTests
{
	[Test]
	public void WaitReturnsImmediateSuccess()
	{
		var result = Run("wait --pid 123 --name SaveButton --timeout-ms 50 --interval-ms 1", MatchingSnapshot());

		Assert.AreEqual(0, result.ExitCode);
		using var json = JsonDocument.Parse(result.Output);
		Assert.True(json.RootElement.GetProperty("data").GetProperty("matched").GetBoolean());
		Assert.AreEqual(1, json.RootElement.GetProperty("data").GetProperty("attempts").GetInt32());
	}

	[Test]
	public void WaitPollsUntilDelayedSuccess()
	{
		var result = Run("wait --pid 123 --name SaveButton --timeout-ms 100 --interval-ms 1", EmptySnapshot(), MatchingSnapshot());

		Assert.AreEqual(0, result.ExitCode);
		using var json = JsonDocument.Parse(result.Output);
		Assert.True(json.RootElement.GetProperty("data").GetProperty("matched").GetBoolean());
		Assert.GreaterOrEqual(json.RootElement.GetProperty("data").GetProperty("attempts").GetInt32(), 2);
	}

	[Test]
	public void WaitRequireMatchReturnsNoMatchOnTimeout()
	{
		var result = Run("wait --pid 123 --name Missing --timeout-ms 5 --interval-ms 1 --require-match", EmptySnapshot());

		Assert.AreEqual(8, result.ExitCode);
		using var json = JsonDocument.Parse(result.Output);
		Assert.AreEqual("no-match", json.RootElement.GetProperty("error").GetProperty("code").GetString());
	}

	private static RunResult Run(string commandLine, params VisualTreeSnapshot[] snapshots)
	{
		var definition = CliRootCommand.Create();
		var output = new StringWriter();
		var session = new FakeSession(snapshots);
		var exitCode = new WaitCommandHandler(
				definition.Options,
				definition.WaitOptions,
				sessionFactory: FakeSessionFactory.Returning(session),
				output: output,
				responseFactory: new CliResponseFactory(() => DateTimeOffset.UnixEpoch))
			.Invoke(Parse(definition.Root, commandLine));

		return new RunResult(exitCode, output.ToString());
	}

	private static ParseResult Parse(RootCommand root, string commandLine)
	{
		var result = root.Parse(commandLine, new ParserConfiguration());
		Assert.IsEmpty(result.Errors);
		return result;
	}

	private static VisualTreeSnapshot EmptySnapshot()
	{
		return new VisualTreeSnapshot(
			new[] { "root" },
			new[] { new VisualTreeNodeDto("root", "Window", null, new string[0], new Dictionary<string, object?> { ["Name"] = "Main", ["IsVisible"] = true }) },
			new[] { "Name", "IsVisible" },
			new Dictionary<string, object?>());
	}

	private static VisualTreeSnapshot MatchingSnapshot()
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

	private sealed record RunResult(int ExitCode, string Output);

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
		private readonly Queue<VisualTreeSnapshot> snapshots;
		private VisualTreeSnapshot? lastSnapshot;

		public FakeSession(IEnumerable<VisualTreeSnapshot> snapshots)
		{
			this.snapshots = new Queue<VisualTreeSnapshot>(snapshots);
		}

		public void Dispose()
		{
		}

		public dynamic Send(IReadOnlyDictionary<string, object> command, int timeoutMs)
		{
			if (snapshots.Count != 0)
				lastSnapshot = snapshots.Dequeue();

			return lastSnapshot!;
		}

		public TargetInfo Target { get; } = new(123, "Example", "Main", "x64", "Example.exe", true);
		public string PipeName { get; } = "wpfpilot-cli-v1-pid-123";
		public dynamic Hello { get; } = new { IsReusable = true };
		public bool IsReusable { get; } = true;
	}
}
