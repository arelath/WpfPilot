namespace WpfPilot.Cli.Services;

public sealed record ActionCommandResult(
	string Action,
	TreeNodeResult? ResolvedTarget,
	object? Result,
	string After,
	object? AfterSnapshot);
