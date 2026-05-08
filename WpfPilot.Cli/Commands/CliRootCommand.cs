namespace WpfPilot.Cli.Commands;

using System;
using System.CommandLine;

public static class CliRootCommand
{
	public static CliRootCommandDefinition Create()
	{
		var commonOptions = CreateCommonOptions();
		var processesOptions = CreateProcessesOptions();
		var root = new RootCommand("Inspect and interact with WPF applications through WpfPilot.");
		root.SetAction(_ => 0);
		AddCommonOptions(root, commonOptions);

		var pipe = CreateCommand("pipe", "Inspect reusable payload pipe state.");
		var pipeStatus = CreateCommand("status", "Return reusable listener status.");
		pipeStatus.SetAction(parseResult => new PipeStatusCommandHandler(commonOptions).Invoke(parseResult));
		pipe.Add(pipeStatus);

		var stream = CreateCommand("stream", "Start a client-controlled stream.");
		stream.SetAction(parseResult => new StreamCommandHandler(commonOptions, "stream").Invoke(parseResult));
		stream.Add(CreateStreamCommand("visual-tree", "Stream visual tree snapshots.", commonOptions));
		stream.Add(CreateStreamCommand("visual-tree-delta", "Stream visual tree changes.", commonOptions));
		stream.Add(CreateStreamCommand("screenshot", "Stream screenshots.", commonOptions));
		stream.Add(CreateStreamCommand("event-log", "Stream target-side event logs.", commonOptions));

		var processes = CreateCommand("processes", "List candidate target processes without injecting.");
		processes.Add(processesOptions.Name);
		processes.Add(processesOptions.WpfOnly);
		processes.SetAction(parseResult => new ProcessesCommandHandler(commonOptions, processesOptions).Invoke(parseResult));

		root.Add(processes);
		var ping = CreateCommand("ping", "Attach to a target and verify the reusable payload.");
		ping.SetAction(parseResult => new PingCommandHandler(commonOptions).Invoke(parseResult));

		root.Add(ping);
		root.Add(pipe);
		root.Add(CreateHandledCommand("tree", "Return a visual tree snapshot.", parseResult => new TreeCommandHandler(commonOptions).Invoke(parseResult)));
		root.Add(CreateHandledCommand("find", "Find visual tree nodes matching filters.", parseResult => new FindCommandHandler(commonOptions).Invoke(parseResult)));
		root.Add(CreateHandledCommand("node", "Return one node by TargetId.", parseResult => new NodeCommandHandler(commonOptions).Invoke(parseResult)));
		root.Add(CreateHandledCommand("props", "Return selected property values for one node.", parseResult => new PropsCommandHandler(commonOptions).Invoke(parseResult)));
		root.Add(CreateHandledCommand("selectors", "Suggest stable selectors for one node.", parseResult => new SelectorsCommandHandler(commonOptions).Invoke(parseResult)));
		root.Add(CreateHandledCommand("screenshot", "Capture the target window or element.", parseResult => new ScreenshotCommandHandler(commonOptions).Invoke(parseResult)));
		root.Add(CreateHandledCommand("wait", "Wait for an element to appear or change.", parseResult => new WaitCommandHandler(commonOptions).Invoke(parseResult)));
		root.Add(stream);
		root.Add(CreateHandledCommand("click", "Click a resolved target element.", parseResult => new ClickCommandHandler(commonOptions).Invoke(parseResult)));
		root.Add(CreateHandledCommand("focus", "Move keyboard focus to a target element.", parseResult => new FocusCommandHandler(commonOptions).Invoke(parseResult)));
		root.Add(CreateHandledCommand("type", "Type text into a target or foreground window.", parseResult => new TypeCommandHandler(commonOptions).Invoke(parseResult)));
		root.Add(CreateHandledCommand("key", "Send physical key presses to the target.", parseResult => new KeyCommandHandler(commonOptions).Invoke(parseResult)));
		root.Add(CreateHandledCommand("set", "Set a target element property.", parseResult => new SetCommandHandler(commonOptions).Invoke(parseResult)));
		root.Add(CreateHandledCommand("raise", "Raise an allow-listed routed event.", parseResult => new RaiseCommandHandler(commonOptions).Invoke(parseResult)));
		root.Add(CreateHandledCommand("invoke", "Invoke an allow-listed target operation.", parseResult => new InvokeCommandHandler(commonOptions).Invoke(parseResult)));

		return new CliRootCommandDefinition(root, commonOptions, processesOptions);
	}

	private static Command CreateCommand(string name, string description)
	{
		var command = new Command(name, description);
		command.SetAction(_ => 0);
		return command;
	}

	private static Command CreateHandledCommand(string name, string description, Func<ParseResult, int> handler)
	{
		var command = new Command(name, description);
		command.SetAction(handler);
		return command;
	}

	private static Command CreateStreamCommand(string name, string description, CliCommonOptions commonOptions)
	{
		return CreateHandledCommand(name, description, parseResult => new StreamCommandHandler(commonOptions, $"stream {name}").Invoke(parseResult));
	}

	private static CliCommonOptions CreateCommonOptions()
	{
		var processId = CreateOption<int?>("--pid", "Target process ID.");
		var processName = CreateOption<string?>("--process", "Target process name.");
		var windowTitle = CreateOption<string?>("--window-title", "Target main window title substring.");
		var timeoutMs = CreateOption<int>("--timeout-ms", "Command timeout in milliseconds.");
		var format = CreateOption<string>("--format", "Output format.");
		var pretty = CreateOption<bool>("--pretty", "Pretty-print JSON output.");
		var debug = CreateOption<bool>("--debug", "Include diagnostic details.");
		var noInject = CreateOption<bool>("--no-inject", "Fail if the reusable payload pipe is not already active.");
		var pipeId = CreateOption<string?>("--pipe-id", "Optional custom reusable pipe identity.");
		var allowActions = CreateOption<bool>("--allow-actions", "Allow mutating action commands when strict mode is enabled.");

		timeoutMs.DefaultValueFactory = _ => 10000;
		format.DefaultValueFactory = _ => "json";
		format.AcceptOnlyFromAmong("json", "text");

		return new CliCommonOptions(
			processId,
			processName,
			windowTitle,
			timeoutMs,
			format,
			pretty,
			debug,
			noInject,
			pipeId,
			allowActions);
	}

	private static CliProcessesOptions CreateProcessesOptions()
	{
		return new CliProcessesOptions(
			CreateOption<string?>("--name", "Filter by process name or window title."),
			CreateOption<bool>("--wpf-only", "Only show likely WPF processes."));
	}

	private static Option<T> CreateOption<T>(string name, string description)
	{
		return new Option<T>(name, Array.Empty<string>())
		{
			Description = description,
			Recursive = true,
		};
	}

	private static void AddCommonOptions(Command root, CliCommonOptions commonOptions)
	{
		root.Add(commonOptions.ProcessId);
		root.Add(commonOptions.ProcessName);
		root.Add(commonOptions.WindowTitle);
		root.Add(commonOptions.TimeoutMs);
		root.Add(commonOptions.Format);
		root.Add(commonOptions.Pretty);
		root.Add(commonOptions.Debug);
		root.Add(commonOptions.NoInject);
		root.Add(commonOptions.PipeId);
		root.Add(commonOptions.AllowActions);
	}
}

public sealed record CliRootCommandDefinition(RootCommand Root, CliCommonOptions Options, CliProcessesOptions ProcessesOptions);

public sealed record CliCommonOptions(
	Option<int?> ProcessId,
	Option<string?> ProcessName,
	Option<string?> WindowTitle,
	Option<int> TimeoutMs,
	Option<string> Format,
	Option<bool> Pretty,
	Option<bool> Debug,
	Option<bool> NoInject,
	Option<string?> PipeId,
	Option<bool> AllowActions);

public sealed record CliProcessesOptions(Option<string?> Name, Option<bool> WpfOnly);
