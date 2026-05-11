namespace WpfPilot.Cli.Commands;

using System;
using System.Collections.Generic;
using System.CommandLine;
using System.IO;
using System.Text.Json;
using WpfPilot.Cli.Connection;
using WpfPilot.Cli.Output;
using WpfPilot.Cli.Services;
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

	protected int ExecuteWithStandardErrorHandling(
		ParseResult parseResult,
		string commandName,
		Func<int> action,
		object? errorDetails = null,
		bool mapArgumentException = false,
		bool mapFileExceptions = false)
	{
		try
		{
			return action();
		}
		catch (ArgumentException ex) when (mapArgumentException)
		{
			return WriteError(parseResult, commandName, new CliError("invalid-arguments", ex.Message, errorDetails));
		}
		catch (IOException ex) when (mapFileExceptions)
		{
			return WriteError(parseResult, commandName, new CliError("invalid-arguments", ex.Message, errorDetails));
		}
		catch (UnauthorizedAccessException ex) when (mapFileExceptions)
		{
			return WriteError(parseResult, commandName, new CliError("invalid-arguments", ex.Message, errorDetails));
		}
		catch (ActionGateException ex)
		{
			return WriteError(parseResult, commandName, new CliError(ex.Code, ex.Message, errorDetails));
		}
		catch (ElementResolutionException ex)
		{
			return WriteError(parseResult, commandName, new CliError(ex.Code, ex.Message, ex.Candidates));
		}
		catch (TargetResolutionException ex)
		{
			return WriteError(parseResult, commandName, new CliError(ex.Code, ex.Message, errorDetails));
		}
		catch (CliAppSessionException ex)
		{
			return WriteError(parseResult, commandName, new CliError(ex.Code, ex.Message, errorDetails));
		}
		catch (TimeoutException ex)
		{
			return WriteError(parseResult, commandName, new CliError("command-timeout", ex.Message, errorDetails));
		}
		catch (InvalidOperationException ex) when (ex.Message.StartsWith("App has exited.", StringComparison.Ordinal))
		{
			return WriteError(parseResult, commandName, new CliError("target-exited", ex.Message, errorDetails));
		}
	}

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
		return WriteError(parseResult, commandName, error, null);
	}

	protected int WriteError(ParseResult parseResult, string commandName, CliError error, TargetInfo? target)
	{
		Output.Write(
			ResponseFactory.Error(commandName, error, target, CreateDebugDiagnostics(parseResult, commandName, error)),
			CreateOutputOptions(parseResult));
		return ExitCodeMapper.Map(error);
	}

	protected int WriteSuccess(ParseResult parseResult, string commandName, TargetInfo? target, object? data)
	{
		Output.Write(
			ResponseFactory.Success(commandName, target, data),
			CreateOutputOptions(parseResult));
		return 0;
	}

	protected CliOutputOptions CreateOutputOptions(ParseResult parseResult)
	{
		return new CliOutputOptions(
			parseResult.GetValue(CommonOptions.Format),
			parseResult.GetValue(CommonOptions.Pretty),
			parseResult.GetValue(CommonOptions.HideEmpty),
			parseResult.GetValue(CommonOptions.UseShortIds));
	}

	protected TargetSelector GetTargetSelector(ParseResult parseResult)
	{
		return TargetSelector.FromParseResult(parseResult, CommonOptions);
	}

	private IReadOnlyList<string>? CreateDebugDiagnostics(ParseResult parseResult, string commandName, CliError error)
	{
		if (!parseResult.GetValue(CommonOptions.Debug))
			return null;

		var diagnostics = new List<string>
		{
			$"debug command={commandName}",
			$"debug errorCode={error.Code}",
		};

		if (error.Details is not null)
			diagnostics.Add($"debug details={SerializeDebugDetails(error.Details)}");

		return diagnostics;
	}

	private static string SerializeDebugDetails(object details)
	{
		try
		{
			return JsonSerializer.Serialize(details, CliOutput.CreateJsonOptions(pretty: false));
		}
		catch
		{
			return details.ToString() ?? string.Empty;
		}
	}

	protected CliCommonOptions CommonOptions { get; }

	protected CliOutput Output { get; }
	protected CliResponseFactory ResponseFactory { get; }
}
