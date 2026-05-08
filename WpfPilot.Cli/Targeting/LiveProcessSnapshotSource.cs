namespace WpfPilot.Cli.Targeting;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;

public sealed class LiveProcessSnapshotSource : IProcessSnapshotSource
{
	public IReadOnlyList<TargetInfo> GetProcesses()
	{
		return Process.GetProcesses()
			.Select(TryCreateTargetInfo)
			.Where(x => x is not null)
			.Cast<TargetInfo>()
			.OrderBy(x => x.ProcessName, StringComparer.OrdinalIgnoreCase)
			.ThenBy(x => x.Pid)
			.ToArray();
	}

	private static TargetInfo? TryCreateTargetInfo(Process process)
	{
		try
		{
			var modules = GetModuleNames(process);
			return new TargetInfo(
				process.Id,
				process.ProcessName,
				GetMainWindowTitle(process),
				GetArchitecture(process),
				GetFramework(modules),
				IsWpfCandidate(modules));
		}
		catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
		{
			return null;
		}
	}

	private static string? GetMainWindowTitle(Process process)
	{
		try
		{
			var title = process.MainWindowTitle;
			return string.IsNullOrWhiteSpace(title) ? null : title;
		}
		catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException)
		{
			return null;
		}
	}

	private static IReadOnlyList<string> GetModuleNames(Process process)
	{
		try
		{
			return process.Modules
				.Cast<ProcessModule>()
				.Select(x => x.ModuleName)
				.Where(x => !string.IsNullOrWhiteSpace(x))
				.ToArray();
		}
		catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException or System.ComponentModel.Win32Exception)
		{
			return Array.Empty<string>();
		}
	}

	private static string GetArchitecture(Process process)
	{
		return process.Id == Environment.ProcessId
			? RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant()
			: "unknown";
	}

	private static string GetFramework(IReadOnlyList<string> moduleNames)
	{
		if (moduleNames.Any(x => x.Equals("System.Runtime.dll", StringComparison.OrdinalIgnoreCase)))
			return "dotnet";

		if (moduleNames.Any(x => x.Equals("clr.dll", StringComparison.OrdinalIgnoreCase) || x.Equals("mscorwks.dll", StringComparison.OrdinalIgnoreCase)))
			return "netframework";

		return "unknown";
	}

	private static bool IsWpfCandidate(IReadOnlyList<string> moduleNames)
	{
		return moduleNames.Any(x =>
			x.StartsWith("wpfgfx_", StringComparison.OrdinalIgnoreCase) ||
			x.Equals("PresentationFramework.dll", StringComparison.OrdinalIgnoreCase) ||
			x.Equals("WindowsBase.dll", StringComparison.OrdinalIgnoreCase));
	}
}
