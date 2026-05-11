namespace WpfPilot.Cli.Targeting;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using WpfPilot.Utility.WindowsAPI;

public sealed class LiveProcessSnapshotSource : IProcessSnapshotSource
{
	public TargetInfo? GetProcess(int pid)
	{
		try
		{
			using var process = Process.GetProcessById(pid);
			return TryCreateTargetInfo(process);
		}
		catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
		{
			return null;
		}
	}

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
		if (process.Id == Environment.ProcessId)
			return RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant();

		try
		{
			return NativeMethods.GetArchitecture(process);
		}
		catch
		{
			return "unknown";
		}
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
			x.Equals("WindowsBase.dll", StringComparison.OrdinalIgnoreCase) ||
			x.Equals("System.Windows.Forms.dll", StringComparison.OrdinalIgnoreCase) ||
			x.Equals("System.Windows.Forms.Primitives.dll", StringComparison.OrdinalIgnoreCase));
	}
}
