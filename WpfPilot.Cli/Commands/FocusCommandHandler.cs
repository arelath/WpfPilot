namespace WpfPilot.Cli.Commands;

using System.CommandLine;

public sealed class FocusCommandHandler : CommandHandlerBase
{
	public FocusCommandHandler(CliCommonOptions commonOptions)
		: base(commonOptions)
	{
	}

	public override int Invoke(ParseResult parseResult)
	{
		var selector = GetTargetSelector(parseResult);
		return WriteNotImplemented(parseResult, "focus", selector, new FocusCommandOptions(selector, parseResult.GetValue(CommonOptions.TimeoutMs)));
	}
}

public sealed record FocusCommandOptions(Targeting.TargetSelector Target, int TimeoutMs);
