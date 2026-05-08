namespace WpfPilot.Cli.Commands;

using System.CommandLine;

public sealed class SelectorsCommandHandler : CommandHandlerBase
{
	public SelectorsCommandHandler(CliCommonOptions commonOptions)
		: base(commonOptions)
	{
	}

	public override int Invoke(ParseResult parseResult)
	{
		var selector = GetTargetSelector(parseResult);
		return WriteNotImplemented(parseResult, "selectors", selector, new SelectorsCommandOptions(selector, parseResult.GetValue(CommonOptions.TimeoutMs)));
	}
}

public sealed record SelectorsCommandOptions(Targeting.TargetSelector Target, int TimeoutMs);
