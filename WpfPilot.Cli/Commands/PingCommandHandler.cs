namespace WpfPilot.Cli.Commands;

using System.CommandLine;

public sealed class PingCommandHandler : CommandHandlerBase
{
	public PingCommandHandler(CliCommonOptions commonOptions)
		: base(commonOptions)
	{
	}

	public override int Invoke(ParseResult parseResult)
	{
		var selector = GetTargetSelector(parseResult);
		return WriteNotImplemented(parseResult, "ping", selector, new PingCommandOptions(selector, parseResult.GetValue(CommonOptions.TimeoutMs)));
	}
}

public sealed record PingCommandOptions(Targeting.TargetSelector Target, int TimeoutMs);
