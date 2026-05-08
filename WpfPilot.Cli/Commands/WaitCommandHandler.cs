namespace WpfPilot.Cli.Commands;

using System.CommandLine;

public sealed class WaitCommandHandler : CommandHandlerBase
{
	public WaitCommandHandler(CliCommonOptions commonOptions)
		: base(commonOptions)
	{
	}

	public override int Invoke(ParseResult parseResult)
	{
		var selector = GetTargetSelector(parseResult);
		return WriteNotImplemented(parseResult, "wait", selector, new WaitCommandOptions(selector, parseResult.GetValue(CommonOptions.TimeoutMs)));
	}
}

public sealed record WaitCommandOptions(Targeting.TargetSelector Target, int TimeoutMs);
