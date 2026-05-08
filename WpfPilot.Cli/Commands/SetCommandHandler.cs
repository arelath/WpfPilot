namespace WpfPilot.Cli.Commands;

using System.CommandLine;

public sealed class SetCommandHandler : CommandHandlerBase
{
	public SetCommandHandler(CliCommonOptions commonOptions)
		: base(commonOptions)
	{
	}

	public override int Invoke(ParseResult parseResult)
	{
		var selector = GetTargetSelector(parseResult);
		return WriteNotImplemented(parseResult, "set", selector, new SetCommandOptions(selector, parseResult.GetValue(CommonOptions.TimeoutMs)));
	}
}

public sealed record SetCommandOptions(Targeting.TargetSelector Target, int TimeoutMs);
