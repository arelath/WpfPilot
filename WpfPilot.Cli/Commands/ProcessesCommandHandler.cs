namespace WpfPilot.Cli.Commands;

using System;
using System.CommandLine;
using System.IO;
using WpfPilot.Cli.Output;
using WpfPilot.Cli.Targeting;

public sealed class ProcessesCommandHandler : ICommandHandler
{
	public ProcessesCommandHandler(
		CliCommonOptions commonOptions,
		CliProcessesOptions options,
		TargetResolver? targetResolver = null,
		TextWriter? output = null,
		TextWriter? error = null,
		CliResponseFactory? responseFactory = null)
	{
		CommonOptions = commonOptions ?? throw new ArgumentNullException(nameof(commonOptions));
		Options = options ?? throw new ArgumentNullException(nameof(options));
		TargetResolver = targetResolver ?? new TargetResolver();
		Output = new CliOutput(output, error);
		ResponseFactory = responseFactory ?? new CliResponseFactory();
	}

	public int Invoke(ParseResult parseResult)
	{
		var nameFilter = parseResult.GetValue(Options.Name);
		var wpfOnly = !parseResult.GetValue(Options.ShowAll);
		var processes = TargetResolver.ListProcesses(nameFilter, wpfOnly);
		var response = new
		{
			count = processes.Count,
			processes,
		};

		Output.Write(
			ResponseFactory.Success("processes", null, response),
			new CliOutputOptions(
				parseResult.GetValue(CommonOptions.Format),
				parseResult.GetValue(CommonOptions.Pretty),
				parseResult.GetValue(CommonOptions.HideEmpty)));

		return 0;
	}

	private CliCommonOptions CommonOptions { get; }
	private CliProcessesOptions Options { get; }
	private TargetResolver TargetResolver { get; }
	private CliOutput Output { get; }
	private CliResponseFactory ResponseFactory { get; }
}
