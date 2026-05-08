namespace WpfPilot.Cli.Commands;

using System.CommandLine;

public sealed class InvokeCommandHandler : CommandHandlerBase
{
	public InvokeCommandHandler(CliCommonOptions commonOptions)
		: base(commonOptions)
	{
	}

	public override int Invoke(ParseResult parseResult)
	{
		var selector = GetTargetSelector(parseResult);
		return WriteNotImplemented(parseResult, "invoke", selector, new InvokeCommandOptions(selector, parseResult.GetValue(CommonOptions.TimeoutMs)));
	}
}

public sealed record InvokeCommandOptions(Targeting.TargetSelector Target, int TimeoutMs);
