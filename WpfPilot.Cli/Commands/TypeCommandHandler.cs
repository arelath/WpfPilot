namespace WpfPilot.Cli.Commands;

using System.CommandLine;

public sealed class TypeCommandHandler : CommandHandlerBase
{
	public TypeCommandHandler(CliCommonOptions commonOptions)
		: base(commonOptions)
	{
	}

	public override int Invoke(ParseResult parseResult)
	{
		var selector = GetTargetSelector(parseResult);
		return WriteNotImplemented(parseResult, "type", selector, new TypeCommandOptions(selector, parseResult.GetValue(CommonOptions.TimeoutMs)));
	}
}

public sealed record TypeCommandOptions(Targeting.TargetSelector Target, int TimeoutMs);
