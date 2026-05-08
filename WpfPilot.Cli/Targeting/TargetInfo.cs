namespace WpfPilot.Cli.Targeting;

public sealed record TargetInfo(
	int Pid,
	string ProcessName,
	string? MainWindowTitle,
	string Architecture,
	string Framework,
	bool IsWpfCandidate);
