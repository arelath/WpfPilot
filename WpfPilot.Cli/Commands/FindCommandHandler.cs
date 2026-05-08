namespace WpfPilot.Cli.Commands;

using System.CommandLine;

public sealed class FindCommandHandler : CommandHandlerBase
{
	public FindCommandHandler(CliCommonOptions commonOptions)
		: base(commonOptions)
	{
	}

	public override int Invoke(ParseResult parseResult)
	{
		var selector = GetTargetSelector(parseResult);
		return WriteNotImplemented(parseResult, "find", selector, new FindCommandOptions(selector, parseResult.GetValue(CommonOptions.TimeoutMs)));
	}
}

public sealed record FindCommandOptions(Targeting.TargetSelector Target, int TimeoutMs);
