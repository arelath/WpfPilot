namespace WpfPilot.Cli.Targeting;

using System.Collections.Generic;

public interface IProcessSnapshotSource
{
	IReadOnlyList<TargetInfo> GetProcesses();
}
