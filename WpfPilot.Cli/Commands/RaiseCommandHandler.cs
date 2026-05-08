namespace WpfPilot.Cli.Commands;

using System.CommandLine;

public sealed class RaiseCommandHandler : CommandHandlerBase
{
	public RaiseCommandHandler(CliCommonOptions commonOptions)
		: base(commonOptions)
	{
	}

	public override int Invoke(ParseResult parseResult)
	{
		var selector = GetTargetSelector(parseResult);
		return WriteNotImplemented(parseResult, "raise", selector, new RaiseCommandOptions(selector, parseResult.GetValue(CommonOptions.TimeoutMs)));
	}
}

public sealed record RaiseCommandOptions(Targeting.TargetSelector Target, int TimeoutMs);
