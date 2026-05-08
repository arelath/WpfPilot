namespace WpfPilot.Cli.Commands;

using System.CommandLine;

public sealed class PropsCommandHandler : CommandHandlerBase
{
	public PropsCommandHandler(CliCommonOptions commonOptions)
		: base(commonOptions)
	{
	}

	public override int Invoke(ParseResult parseResult)
	{
		var selector = GetTargetSelector(parseResult);
		return WriteNotImplemented(parseResult, "props", selector, new PropsCommandOptions(selector, parseResult.GetValue(CommonOptions.TimeoutMs)));
	}
}

public sealed record PropsCommandOptions(Targeting.TargetSelector Target, int TimeoutMs);
