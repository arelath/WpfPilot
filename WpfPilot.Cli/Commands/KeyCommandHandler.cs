namespace WpfPilot.Cli.Commands;

using System.CommandLine;

public sealed class KeyCommandHandler : CommandHandlerBase
{
	public KeyCommandHandler(CliCommonOptions commonOptions)
		: base(commonOptions)
	{
	}

	public override int Invoke(ParseResult parseResult)
	{
		var selector = GetTargetSelector(parseResult);
		return WriteNotImplemented(parseResult, "key", selector, new KeyCommandOptions(selector, parseResult.GetValue(CommonOptions.TimeoutMs)));
	}
}

public sealed record KeyCommandOptions(Targeting.TargetSelector Target, int TimeoutMs);
