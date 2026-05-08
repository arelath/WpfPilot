namespace WpfPilot.Cli.Connection;

using System.CommandLine;
using WpfPilot.Cli.Commands;

public sealed class CliAttachOptions
{
	public bool AllowInject { get; set; } = true;
	public int TimeoutMs { get; set; } = 10000;
	public string? PipeId { get; set; }

	public static CliAttachOptions FromParseResult(ParseResult parseResult, CliCommonOptions commonOptions)
	{
		return new CliAttachOptions
		{
			AllowInject = !parseResult.GetValue(commonOptions.NoInject),
			PipeId = parseResult.GetValue(commonOptions.PipeId),
			TimeoutMs = parseResult.GetValue(commonOptions.TimeoutMs),
		};
	}
}
