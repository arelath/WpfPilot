namespace WpfPilot.Cli.Commands;

using System.CommandLine;

public sealed class NodeCommandHandler : CommandHandlerBase
{
	public NodeCommandHandler(CliCommonOptions commonOptions)
		: base(commonOptions)
	{
	}

	public override int Invoke(ParseResult parseResult)
	{
		var selector = GetTargetSelector(parseResult);
		return WriteNotImplemented(parseResult, "node", selector, new NodeCommandOptions(selector, parseResult.GetValue(CommonOptions.TimeoutMs)));
	}
}

public sealed record NodeCommandOptions(Targeting.TargetSelector Target, int TimeoutMs);
