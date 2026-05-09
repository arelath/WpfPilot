namespace WpfPilot.Cli;

using System.CommandLine;
using System.Linq;
using WpfPilot.Cli.Commands;
using WpfPilot.Cli.Configuration;
using WpfPilot.Cli.Output;
using WpfPilot.Cli.Targeting;

public static class Program
{
	public static int Main(string[] args)
	{
		return Run(args, CliDefaultsStore.DefaultPath);
	}

	public static int Run(string[] args, string defaultsPath)
	{
		var helpRequest = IsHelpRequest(args);
		var defaults = CliDefaults.CreateBuiltIn();
		if (!IsConfigResetCommand(args))
		{
			try
			{
				defaults = CliDefaultsStore.LoadOrCreate(defaultsPath);
			}
			catch (CliDefaultsException ex)
			{
				if (helpRequest)
					System.Console.Error.WriteLine($"Warning: {ex.Message}");
				else
					return WriteError(GetCommandName(args), new CliError("invalid-config", ex.Message));
			}
		}

		var definition = CliRootCommand.Create(defaults, defaultsPath);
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
			(args[0] == "config" || args[0] == "pipe" || args[0] == "stream") &&
			!args[1].StartsWith("-", System.StringComparison.Ordinal))
		{
			return $"{args[0]} {args[1]}";
		}

		return args[0];
	}

	private static bool IsHelpRequest(string[] args)
	{
		return args.Length == 0 || args.Any(x => x == "--help" || x == "-h" || x == "/?");
	}

	private static bool IsConfigResetCommand(string[] args)
	{
		return args.Length > 1 && args[0] == "config" && args[1] == "reset";
	}
}
