namespace WpfPilot.Cli.Commands;

using System.CommandLine;

public sealed class PipeStatusCommandHandler : CommandHandlerBase
{
	public PipeStatusCommandHandler(CliCommonOptions commonOptions)
		: base(commonOptions)
	{
	}

	public override int Invoke(ParseResult parseResult)
	{
		var selector = GetTargetSelector(parseResult);
		return WriteNotImplemented(parseResult, "pipe status", selector, new PipeStatusCommandOptions(selector, parseResult.GetValue(CommonOptions.TimeoutMs)));
	}
}

public sealed record PipeStatusCommandOptions(Targeting.TargetSelector Target, int TimeoutMs);
