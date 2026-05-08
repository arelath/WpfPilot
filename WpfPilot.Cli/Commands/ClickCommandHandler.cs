namespace WpfPilot.Cli.Commands;

using System.CommandLine;

public sealed class ClickCommandHandler : CommandHandlerBase
{
	public ClickCommandHandler(CliCommonOptions commonOptions)
		: base(commonOptions)
	{
	}

	public override int Invoke(ParseResult parseResult)
	{
		var selector = GetTargetSelector(parseResult);
		return WriteNotImplemented(parseResult, "click", selector, new ClickCommandOptions(selector, parseResult.GetValue(CommonOptions.TimeoutMs)));
	}
}

public sealed record ClickCommandOptions(Targeting.TargetSelector Target, int TimeoutMs);
