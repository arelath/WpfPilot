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
		var explicitProcessId = WasSpecified(parseResult, options.ProcessId);
		var explicitProcessName = WasSpecified(parseResult, options.ProcessName);
		var explicitWindowTitle = WasSpecified(parseResult, options.WindowTitle);
		if (explicitProcessId || explicitProcessName || explicitWindowTitle)
		{
			return new TargetSelector(
				explicitProcessId ? parseResult.GetValue(options.ProcessId) : null,
				explicitProcessName ? parseResult.GetValue(options.ProcessName) : null,
				explicitWindowTitle ? parseResult.GetValue(options.WindowTitle) : null,
				parseResult.GetValue(options.PipeId));
		}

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

	private static bool WasSpecified<T>(ParseResult parseResult, Option<T> option)
	{
		var result = parseResult.GetResult(option);
		return result is not null && !result.Implicit;
	}
}
