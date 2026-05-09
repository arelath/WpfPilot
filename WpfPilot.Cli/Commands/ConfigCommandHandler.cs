namespace WpfPilot.Cli.Commands;

using System.CommandLine;
using System.IO;
using WpfPilot.Cli.Configuration;
using WpfPilot.Cli.Output;

public sealed class ConfigCommandHandler : CommandHandlerBase
{
	public ConfigCommandHandler(
		CliCommonOptions commonOptions,
		CliConfigOptions configOptions,
		string defaultsPath,
		TextWriter? output = null,
		TextWriter? error = null,
		CliResponseFactory? responseFactory = null)
		: base(commonOptions, output, error, responseFactory)
	{
		ConfigOptions = configOptions;
		DefaultsPath = defaultsPath;
	}

	public override int Invoke(ParseResult parseResult)
	{
		return Get(parseResult);
	}

	public int Get(ParseResult parseResult)
	{
		return Invoke(parseResult, "config get", () =>
		{
			var path = parseResult.GetValue(ConfigOptions.GetPath);
			var editor = new CliDefaultsEditor(DefaultsPath);
			return string.IsNullOrWhiteSpace(path) ? editor.GetAll() : editor.Get(path);
		});
	}

	public int Set(ParseResult parseResult)
	{
		return Invoke(parseResult, "config set", () =>
		{
			var path = parseResult.GetValue(ConfigOptions.SetPath);
			var value = parseResult.GetValue(ConfigOptions.SetValue);
			var json = parseResult.GetValue(ConfigOptions.SetJson);
			return new CliDefaultsEditor(DefaultsPath).Set(path, value, json);
		});
	}

	public int Clear(ParseResult parseResult)
	{
		return Invoke(parseResult, "config clear", () =>
		{
			var path = parseResult.GetValue(ConfigOptions.ClearPath);
			return new CliDefaultsEditor(DefaultsPath).Clear(path);
		});
	}

	public int Reset(ParseResult parseResult)
	{
		if (!parseResult.GetValue(ConfigOptions.ResetYes))
		{
			return WriteError(
				parseResult,
				"config reset",
				new CliError("invalid-arguments", "`config reset` requires --yes."));
		}

		return Invoke(parseResult, "config reset", () => new CliDefaultsEditor(DefaultsPath).Reset());
	}

	private int Invoke(ParseResult parseResult, string commandName, System.Func<object> action)
	{
		try
		{
			return WriteSuccess(parseResult, commandName, null, action());
		}
		catch (CliDefaultsEditException ex)
		{
			return WriteError(parseResult, commandName, new CliError(ex.Code, ex.Message));
		}
		catch (CliDefaultsException ex)
		{
			return WriteError(parseResult, commandName, new CliError("invalid-config", ex.Message));
		}
	}

	private CliConfigOptions ConfigOptions { get; }
	private string DefaultsPath { get; }
}
