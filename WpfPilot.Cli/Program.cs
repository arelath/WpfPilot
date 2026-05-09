namespace WpfPilot.Cli;

using System.CommandLine;
using System.Linq;
using WpfPilot.Cli.Commands;
using WpfPilot.Cli.Output;
using WpfPilot.Cli.Targeting;

public static class Program
{
	public static int Main(string[] args)
	{
		var definition = CliRootCommand.Create();
		if (args.Length == 0)
			return definition.Root.Parse(new[] { "--help" }, new ParserConfiguration()).Invoke(new InvocationConfiguration());

		var parseResult = definition.Root.Parse(args, new ParserConfiguration());
		if (parseResult.Errors.Count != 0)
		{
			var message = string.Join(" ", parseResult.Errors.Select(x => x.Message));
			return WriteError(GetCommandName(args), new CliError("invalid-arguments", message));
		}

		try
		{
			return parseResult.Invoke(new InvocationConfiguration());
		}
		catch (TargetResolutionException ex)
		{
			return WriteError(GetCommandName(args), new CliError(ex.Code, ex.Message));
		}
		catch (System.TimeoutException ex)
		{
			return WriteError(GetCommandName(args), new CliError("command-timeout", ex.Message));
		}
		catch (System.Exception ex)
		{
			return WriteError(GetCommandName(args), new CliError("unexpected-error", ex.Message));
		}
	}

	private static int WriteError(string command, CliError error)
	{
		var response = new CliResponseFactory().Error(command, error);
		new CliOutput().Write(response, CliOutputOptions.Json);
		return ExitCodeMapper.Map(error);
	}

	private static string GetCommandName(string[] args)
	{
		if (args.Length == 0 || args[0].StartsWith("-", System.StringComparison.Ordinal))
			return "root";

		if (args.Length > 1 &&
			(args[0] == "pipe" || args[0] == "stream") &&
			!args[1].StartsWith("-", System.StringComparison.Ordinal))
		{
			return $"{args[0]} {args[1]}";
		}

		return args[0];
	}
}
