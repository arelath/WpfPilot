namespace WpfPilot.Cli.Commands;

using System.CommandLine;

public sealed class ScreenshotCommandHandler : CommandHandlerBase
{
	public ScreenshotCommandHandler(CliCommonOptions commonOptions)
		: base(commonOptions)
	{
	}

	public override int Invoke(ParseResult parseResult)
	{
		var selector = GetTargetSelector(parseResult);
		return WriteNotImplemented(parseResult, "screenshot", selector, new ScreenshotCommandOptions(selector, parseResult.GetValue(CommonOptions.TimeoutMs)));
	}
}

public sealed record ScreenshotCommandOptions(Targeting.TargetSelector Target, int TimeoutMs);
