namespace WpfPilot.Cli.Targeting;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public sealed class TargetResolver
{
	public TargetResolver(IProcessSnapshotSource? processSnapshotSource = null)
	{
		ProcessSnapshotSource = processSnapshotSource ?? new LiveProcessSnapshotSource();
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

		var candidates = ProcessSnapshotSource.GetProcesses();
		IReadOnlyList<TargetInfo> matches;
		if (!string.IsNullOrWhiteSpace(selector.ProcessName))
		{
			matches = ResolveByProcessName(candidates, selector.ProcessName).ToArray();
		}
		else
		{
			matches = candidates
				.Where(x => x.MainWindowTitle?.IndexOf(selector.WindowTitle!, StringComparison.OrdinalIgnoreCase) >= 0)
				.ToArray();
		}

		if (matches.Count == 0)
			throw new TargetResolutionException("target-not-found", "No process matched the target selector.");

		if (matches.Count > 1)
			throw new TargetResolutionException("ambiguous-target", "More than one process matched the target selector.");

		return matches[0];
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
		var normalizedName = Path.GetFileNameWithoutExtension(processName);
		var exactMatches = candidates
			.Where(x => x.ProcessName.Equals(normalizedName, StringComparison.OrdinalIgnoreCase))
			.ToArray();

		if (exactMatches.Length != 0)
			return exactMatches;

		return candidates.Where(x => x.ProcessName.IndexOf(normalizedName, StringComparison.OrdinalIgnoreCase) >= 0);
	}

	private IProcessSnapshotSource ProcessSnapshotSource { get; }
}
