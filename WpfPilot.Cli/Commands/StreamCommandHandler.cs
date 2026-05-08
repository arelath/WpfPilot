namespace WpfPilot.Cli.Commands;

using System.CommandLine;

public sealed class StreamCommandHandler : CommandHandlerBase
{
	public StreamCommandHandler(CliCommonOptions commonOptions, string commandName)
		: base(commonOptions)
	{
		CommandName = commandName;
	}

	public override int Invoke(ParseResult parseResult)
	{
		var selector = GetTargetSelector(parseResult);
		return WriteNotImplemented(parseResult, CommandName, selector, new StreamCommandOptions(CommandName, selector, parseResult.GetValue(CommonOptions.TimeoutMs)));
	}

	private string CommandName { get; }
}

public sealed record StreamCommandOptions(string CommandName, Targeting.TargetSelector Target, int TimeoutMs);
