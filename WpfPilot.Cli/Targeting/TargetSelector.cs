namespace WpfPilot.Cli.Targeting;

using System.CommandLine;
using WpfPilot.Cli.Commands;

public sealed record TargetSelector(
	int? ProcessId,
	string? ProcessName,
	string? WindowTitle,
	string? PipeId)
{
	public static TargetSelector FromParseResult(ParseResult parseResult, CliCommonOptions options)
	{
		return new TargetSelector(
			parseResult.GetValue(options.ProcessId),
			parseResult.GetValue(options.ProcessName),
			parseResult.GetValue(options.WindowTitle),
			parseResult.GetValue(options.PipeId));
	}

	public int SelectorCount =>
		(ProcessId.HasValue ? 1 : 0) +
		(string.IsNullOrWhiteSpace(ProcessName) ? 0 : 1) +
		(string.IsNullOrWhiteSpace(WindowTitle) ? 0 : 1);
}
