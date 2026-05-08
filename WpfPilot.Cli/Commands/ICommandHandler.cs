namespace WpfPilot.Cli.Commands;

using System.CommandLine;

public interface ICommandHandler
{
	int Invoke(ParseResult parseResult);
}
