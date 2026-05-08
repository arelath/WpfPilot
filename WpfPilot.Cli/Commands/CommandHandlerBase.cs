namespace WpfPilot.Cli.Commands;

using System.CommandLine;
using System.IO;
using WpfPilot.Cli.Output;
using WpfPilot.Cli.Targeting;

public abstract class CommandHandlerBase : ICommandHandler
{
	protected CommandHandlerBase(
		CliCommonOptions commonOptions,
		TextWriter? output = null,
		TextWriter? error = null,
		CliResponseFactory? responseFactory = null)
	{
		CommonOptions = commonOptions;
		Output = new CliOutput(output, error);
		ResponseFactory = responseFactory ?? new CliResponseFactory();
	}

	public abstract int Invoke(ParseResult parseResult);

	protected int WriteNotImplemented(ParseResult parseResult, string commandName, TargetSelector selector, object options)
	{
		if (selector.SelectorCount == 0)
		{
			return WriteError(
				parseResult,
				commandName,
				new CliError("invalid-arguments", "A target selector is required. Use --pid, --process, or --window-title.", options));
		}

		if (selector.SelectorCount > 1)
		{
			return WriteError(
				parseResult,
				commandName,
				new CliError("invalid-arguments", "Use exactly one target selector: --pid, --process, or --window-title.", options));
		}

		return WriteError(
			parseResult,
			commandName,
			new CliError("not-implemented", $"The `{commandName}` command is recognized, but its behavior has not been implemented yet.", options));
	}

	protected int WriteError(ParseResult parseResult, string commandName, CliError error)
	{
		Output.Write(
			ResponseFactory.Error(commandName, error),
			new CliOutputOptions(parseResult.GetValue(CommonOptions.Format), parseResult.GetValue(CommonOptions.Pretty)));
		return ExitCodeMapper.Map(error);
	}

	protected TargetSelector GetTargetSelector(ParseResult parseResult)
	{
		return TargetSelector.FromParseResult(parseResult, CommonOptions);
	}

	protected CliCommonOptions CommonOptions { get; }

	private CliOutput Output { get; }
	private CliResponseFactory ResponseFactory { get; }
}
