namespace WpfPilot.Cli.Commands;

using System.CommandLine;

public sealed class TreeCommandHandler : CommandHandlerBase
{
	public TreeCommandHandler(CliCommonOptions commonOptions)
		: base(commonOptions)
	{
	}

	public override int Invoke(ParseResult parseResult)
	{
		var selector = GetTargetSelector(parseResult);
		return WriteNotImplemented(parseResult, "tree", selector, new TreeCommandOptions(selector, parseResult.GetValue(CommonOptions.TimeoutMs)));
	}
}

public sealed record TreeCommandOptions(Targeting.TargetSelector Target, int TimeoutMs);
