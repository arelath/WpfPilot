namespace WpfPilot.Cli.Targeting;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public sealed class TargetResolver
{
	public TargetResolver(IProcessSnapshotSource? processSnapshotSource = null, IProcessNameCache? processNameCache = null)
	{
		ProcessSnapshotSource = processSnapshotSource ?? new LiveProcessSnapshotSource();
		ProcessNameCache = processNameCache ?? new FileProcessNameCache();
	}

	public TargetInfo Resolve(TargetSelector selector)
	{
		_ = selector ?? throw new ArgumentNullException(nameof(selector));

		if (selector.SelectorCount == 0)
			throw new TargetResolutionException("invalid-arguments", "A target selector is required. Use --pid, --process, or --window-title.");

		if (selector.SelectorCount > 1)
			throw new TargetResolutionException("invalid-arguments", "Use exactly one target selector: --pid, --process, or --window-title.");

		if (selector.ProcessId.HasValue)
		{
			var process = ProcessSnapshotSource.GetProcess(selector.ProcessId.Value);
			if (process is null)
				throw new TargetResolutionException("target-not-found", "No process matched the target selector.");

			return process;
		}

		if (!string.IsNullOrWhiteSpace(selector.ProcessName))
		{
			var cachedProcess = TryResolveCachedProcessName(selector.ProcessName);
			if (cachedProcess is not null)
				return cachedProcess;

			var candidates = ProcessSnapshotSource.GetProcesses();
			var matches = ResolveByProcessName(candidates, selector.ProcessName).ToArray();
			if (matches.Length == 0)
				throw new TargetResolutionException("target-not-found", "No process matched the target selector.");

			if (matches.Length > 1)
				throw new TargetResolutionException("ambiguous-target", "More than one process matched the target selector.");

			ProcessNameCache.Set(NormalizeProcessName(selector.ProcessName), matches[0].Pid);
			return matches[0];
		}
		else
		{
			var candidates = ProcessSnapshotSource.GetProcesses();
			var matches = candidates
				.Where(x => x.MainWindowTitle?.IndexOf(selector.WindowTitle!, StringComparison.OrdinalIgnoreCase) >= 0)
				.ToArray();

			if (matches.Length == 0)
				throw new TargetResolutionException("target-not-found", "No process matched the target selector.");

			if (matches.Length > 1)
				throw new TargetResolutionException("ambiguous-target", "More than one process matched the target selector.");

			return matches[0];
		}
	}

	public IReadOnlyList<TargetInfo> ListProcesses(string? nameFilter = null, bool wpfOnly = false)
	{
		var processes = ProcessSnapshotSource.GetProcesses().AsEnumerable();
		if (!string.IsNullOrWhiteSpace(nameFilter))
		{
			processes = processes.Where(x =>
				x.ProcessName.IndexOf(nameFilter, StringComparison.OrdinalIgnoreCase) >= 0 ||
				x.MainWindowTitle?.IndexOf(nameFilter, StringComparison.OrdinalIgnoreCase) >= 0);
		}

		if (wpfOnly)
			processes = processes.Where(x => x.IsWpfCandidate);

		return processes
			.OrderBy(x => x.ProcessName, StringComparer.OrdinalIgnoreCase)
			.ThenBy(x => x.Pid)
			.ToArray();
	}

	private static IEnumerable<TargetInfo> ResolveByProcessName(IReadOnlyList<TargetInfo> candidates, string processName)
	{
		var normalizedName = NormalizeProcessName(processName);
		var exactMatches = candidates
			.Where(x => x.ProcessName.Equals(normalizedName, StringComparison.OrdinalIgnoreCase))
			.ToArray();

		if (exactMatches.Length != 0)
			return exactMatches;

		return candidates.Where(x => x.ProcessName.IndexOf(normalizedName, StringComparison.OrdinalIgnoreCase) >= 0);
	}

	private TargetInfo? TryResolveCachedProcessName(string processName)
	{
		var normalizedName = NormalizeProcessName(processName);
		var cachedPid = ProcessNameCache.TryGet(normalizedName);
		if (!cachedPid.HasValue)
			return null;

		var process = ProcessSnapshotSource.GetProcess(cachedPid.Value);
		if (process is not null && IsProcessNameMatch(process, normalizedName))
			return process;

		ProcessNameCache.Remove(normalizedName);
		return null;
	}

	private static bool IsProcessNameMatch(TargetInfo process, string normalizedProcessName)
	{
		return process.ProcessName.Equals(normalizedProcessName, StringComparison.OrdinalIgnoreCase) ||
			process.ProcessName.IndexOf(normalizedProcessName, StringComparison.OrdinalIgnoreCase) >= 0;
	}

	private static string NormalizeProcessName(string processName)
	{
		return Path.GetFileNameWithoutExtension(processName).Trim();
	}

	private IProcessSnapshotSource ProcessSnapshotSource { get; }
	private IProcessNameCache ProcessNameCache { get; }
}
