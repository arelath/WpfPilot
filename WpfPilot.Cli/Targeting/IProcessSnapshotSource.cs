namespace WpfPilot.Cli.Targeting;

using System.Collections.Generic;

public interface IProcessSnapshotSource
{
	TargetInfo? GetProcess(int pid);

	IReadOnlyList<TargetInfo> GetProcesses();
}
