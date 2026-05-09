namespace WpfPilot.Cli.Tests;

using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using WpfPilot.Cli.Commands;
using WpfPilot.Cli.Targeting;

[TestFixture]
public sealed class TargetResolverTests
{
	[Test]
	public void ResolvesByPid()
	{
		var source = CreateSource();
		var resolver = new TargetResolver(source);

		var target = resolver.Resolve(new TargetSelector(200, null, null, null));

		Assert.AreEqual(200, target.Pid);
		Assert.AreEqual("BetaApp", target.ProcessName);
		Assert.AreEqual(1, source.GetProcessCalls);
		Assert.AreEqual(0, source.GetProcessesCalls);
	}

	[Test]
	public void ResolvesByExactProcessName()
	{
		var resolver = CreateResolver();

		var target = resolver.Resolve(new TargetSelector(null, "AlphaApp.exe", null, null));

		Assert.AreEqual(100, target.Pid);
	}

	[Test]
	public void ResolvesByWindowTitleSubstring()
	{
		var resolver = CreateResolver();

		var target = resolver.Resolve(new TargetSelector(null, null, "Settings", null));

		Assert.AreEqual(200, target.Pid);
	}

	[Test]
	public void ThrowsWhenTargetSelectorIsMissing()
	{
		var resolver = CreateResolver();

		var exception = Assert.Throws<TargetResolutionException>(() => resolver.Resolve(new TargetSelector(null, null, null, null)));

		Assert.AreEqual("invalid-arguments", exception!.Code);
	}

	[Test]
	public void ThrowsWhenMoreThanOneSelectorIsProvided()
	{
		var resolver = CreateResolver();

		var exception = Assert.Throws<TargetResolutionException>(() => resolver.Resolve(new TargetSelector(100, "AlphaApp", null, null)));

		Assert.AreEqual("invalid-arguments", exception!.Code);
	}

	[Test]
	public void ThrowsWhenProcessNameIsAmbiguous()
	{
		var resolver = CreateResolver();

		var exception = Assert.Throws<TargetResolutionException>(() => resolver.Resolve(new TargetSelector(null, "App", null, null)));

		Assert.AreEqual("ambiguous-target", exception!.Code);
	}

	[Test]
	public void ThrowsWhenTargetIsMissing()
	{
		var resolver = CreateResolver();

		var exception = Assert.Throws<TargetResolutionException>(() => resolver.Resolve(new TargetSelector(999, null, null, null)));

		Assert.AreEqual("target-not-found", exception!.Code);
	}

	[Test]
	public void ListProcessesFiltersByNameAndWpfCandidates()
	{
		var resolver = CreateResolver();

		var matches = resolver.ListProcesses("App", wpfOnly: true);

		Assert.AreEqual(new[] { 100, 200 }, matches.Select(x => x.Pid).ToArray());
	}

	[Test]
	public void TargetSelectorReadsCommonOptionsFromParseResult()
	{
		var definition = CliRootCommand.Create();
		var result = definition.Root.Parse("tree --pid 123 --pipe-id custom", new System.CommandLine.ParserConfiguration());

		var selector = TargetSelector.FromParseResult(result, definition.Options);

		Assert.AreEqual(123, selector.ProcessId);
		Assert.AreEqual("custom", selector.PipeId);
		Assert.AreEqual(1, selector.SelectorCount);
	}

	private static TargetResolver CreateResolver()
	{
		return new TargetResolver(CreateSource());
	}

	private static FakeProcessSnapshotSource CreateSource()
	{
		return new FakeProcessSnapshotSource(
			new TargetInfo(100, "AlphaApp", "Alpha Main", "x64", "dotnet", true),
			new TargetInfo(200, "BetaApp", "Beta Settings", "x64", "netframework", true),
			new TargetInfo(300, "GammaService", null, "x64", "unknown", false));
	}

	private sealed class FakeProcessSnapshotSource : IProcessSnapshotSource
	{
		public FakeProcessSnapshotSource(params TargetInfo[] processes)
		{
			Processes = processes;
		}

		public IReadOnlyList<TargetInfo> GetProcesses()
		{
			GetProcessesCalls++;
			return Processes;
		}

		public TargetInfo? GetProcess(int pid)
		{
			GetProcessCalls++;
			return Processes.FirstOrDefault(x => x.Pid == pid);
		}

		public int GetProcessCalls { get; private set; }
		public int GetProcessesCalls { get; private set; }

		private IReadOnlyList<TargetInfo> Processes { get; }
	}
}
