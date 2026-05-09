namespace WpfPilot.Cli.Tests;

using System.Collections.Generic;
using System.CommandLine;
using System.IO;
using System.Linq;
using System.Text.Json;
using NUnit.Framework;
using WpfPilot.Cli.Commands;
using WpfPilot.Cli.Output;
using WpfPilot.Cli.Targeting;

[TestFixture]
public sealed class ProcessesCommandHandlerTests
{
	[Test]
	public void ProcessesDefaultsToWpfCandidatesOnly()
	{
		var result = Invoke("processes");

		Assert.AreEqual(new[] { 100, 200 }, ReadPids(result.Output));
	}

	[Test]
	public void ProcessesShowAllIncludesNonWpfCandidates()
	{
		var result = Invoke("processes --show-all");

		Assert.AreEqual(new[] { 100, 200, 300 }, ReadPids(result.Output));
	}

	private static CommandResult Invoke(string commandLine)
	{
		var definition = CliRootCommand.Create();
		var output = new StringWriter();
		var parseResult = Parse(definition.Root, commandLine);
		var resolver = new TargetResolver(new FakeProcessSnapshotSource(
			new TargetInfo(100, "AlphaApp", "Alpha Main", "x64", "dotnet", true),
			new TargetInfo(200, "BetaApp", "Beta Settings", "x64", "netframework", true),
			new TargetInfo(300, "GammaService", null, "x64", "unknown", false)));

		var exitCode = new ProcessesCommandHandler(
				definition.Options,
				definition.ProcessesOptions,
				resolver,
				output: output,
				responseFactory: new CliResponseFactory())
			.Invoke(parseResult);

		Assert.AreEqual(0, exitCode);
		return new CommandResult(exitCode, output.ToString());
	}

	private static int[] ReadPids(string output)
	{
		using var json = JsonDocument.Parse(output);
		return json.RootElement
			.GetProperty("data")
			.GetProperty("processes")
			.EnumerateArray()
			.Select(x => x.GetProperty("pid").GetInt32())
			.ToArray();
	}

	private static ParseResult Parse(RootCommand root, string commandLine)
	{
		var result = root.Parse(commandLine, new ParserConfiguration());
		Assert.IsEmpty(result.Errors, commandLine);
		return result;
	}

	private sealed record CommandResult(int ExitCode, string Output);

	private sealed class FakeProcessSnapshotSource : IProcessSnapshotSource
	{
		public FakeProcessSnapshotSource(params TargetInfo[] processes)
		{
			Processes = processes;
		}

		public IReadOnlyList<TargetInfo> GetProcesses()
		{
			return Processes;
		}

		public TargetInfo? GetProcess(int pid)
		{
			return Processes.FirstOrDefault(x => x.Pid == pid);
		}

		private IReadOnlyList<TargetInfo> Processes { get; }
	}
}
