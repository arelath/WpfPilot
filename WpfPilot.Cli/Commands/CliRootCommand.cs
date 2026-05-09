namespace WpfPilot.Cli.Commands;

using System;
using System.CommandLine;

public static class CliRootCommand
{
	public static CliRootCommandDefinition Create()
	{
		var commonOptions = CreateCommonOptions();
		var processesOptions = CreateProcessesOptions();
		var treeOptions = CreateTreeOptions();
		var findOptions = CreateFindOptions();
		var nodeOptions = CreateNodeOptions();
		var propsOptions = CreatePropsOptions();
		var selectorsOptions = CreateSelectorsOptions();
		var screenshotOptions = CreateScreenshotOptions();
		var waitOptions = CreateWaitOptions();
		var streamOptions = CreateStreamOptions();
		var clickOptions = CreateClickOptions();
		var focusOptions = CreateFocusOptions();
		var typeOptions = CreateTypeOptions();
		var keyOptions = CreateKeyOptions();
		var setOptions = CreateSetOptions();
		var raiseOptions = CreateRaiseOptions();
		var invokeOptions = CreateInvokeOptions();
		var root = new RootCommand("Inspect and interact with WPF applications through WpfPilot.");
		root.SetAction(_ => 0);
		AddCommonOptions(root, commonOptions);

		var pipe = CreateCommand("pipe", "Inspect reusable payload pipe state.");
		var pipeStatus = CreateCommand("status", "Return reusable listener status.");
		pipeStatus.SetAction(parseResult => new PipeStatusCommandHandler(commonOptions).Invoke(parseResult));
		pipe.Add(pipeStatus);

		var stream = CreateCommand("stream", "Start a client-controlled stream.");
		stream.SetAction(parseResult => new StreamCommandHandler(commonOptions, streamOptions, "stream", null).Invoke(parseResult));
		stream.Add(CreateStreamCommand("visual-tree", "Stream visual tree snapshots.", commonOptions, streamOptions));
		stream.Add(CreateStreamCommand("visual-tree-delta", "Stream visual tree changes.", commonOptions, streamOptions));
		stream.Add(CreateStreamCommand("screenshot", "Stream screenshots.", commonOptions, streamOptions));
		stream.Add(CreateStreamCommand("event-log", "Stream target-side event logs.", commonOptions, streamOptions));

		var processes = CreateCommand("processes", "List candidate target processes without injecting.");
		processes.Add(processesOptions.Name);
		processes.Add(processesOptions.ShowAll);
		processes.SetAction(parseResult => new ProcessesCommandHandler(commonOptions, processesOptions).Invoke(parseResult));

		root.Add(processes);
		var ping = CreateCommand("ping", "Attach to a target and verify the reusable payload.");
		ping.SetAction(parseResult => new PingCommandHandler(commonOptions).Invoke(parseResult));

		root.Add(ping);
		root.Add(pipe);
		var tree = CreateHandledCommand("tree", "Return a visual tree snapshot.", parseResult => new TreeCommandHandler(commonOptions, treeOptions).Invoke(parseResult));
		tree.Add(treeOptions.Shape);
		tree.Add(treeOptions.Root);
		tree.Add(treeOptions.MaxDepth);
		tree.Add(treeOptions.Limit);
		tree.Add(treeOptions.Properties);
		tree.Add(treeOptions.IncludePath);
		tree.Add(treeOptions.IncludeHidden);
		root.Add(tree);
		var find = CreateHandledCommand("find", "Find visual tree nodes matching filters.", parseResult => new FindCommandHandler(commonOptions, findOptions).Invoke(parseResult));
		find.Add(findOptions.Type);
		find.Add(findOptions.TypeContains);
		find.Add(findOptions.Name);
		find.Add(findOptions.AutomationId);
		find.Add(findOptions.Text);
		find.Add(findOptions.PropertyEquals);
		find.Add(findOptions.PropertyContains);
		find.Add(findOptions.PropertyRegex);
		find.Add(findOptions.Visible);
		find.Add(findOptions.Enabled);
		find.Add(findOptions.CaseSensitive);
		find.Add(findOptions.Limit);
		find.Add(findOptions.Include);
		find.Add(findOptions.RequireMatch);
		root.Add(find);
		var node = CreateHandledCommand("node", "Return one node by TargetId.", parseResult => new NodeCommandHandler(commonOptions, nodeOptions).Invoke(parseResult));
		node.Add(nodeOptions.TargetId);
		node.Add(nodeOptions.Properties);
		node.Add(nodeOptions.Ancestors);
		node.Add(nodeOptions.Children);
		node.Add(nodeOptions.Subtree);
		node.Add(nodeOptions.SubtreeDepth);
		root.Add(node);

		var props = CreateHandledCommand("props", "Return selected property values for one node.", parseResult => new PropsCommandHandler(commonOptions, propsOptions).Invoke(parseResult));
		props.Add(propsOptions.TargetId);
		props.Add(propsOptions.Properties);
		root.Add(props);

		var selectors = CreateHandledCommand("selectors", "Suggest stable selectors for one node.", parseResult => new SelectorsCommandHandler(commonOptions, selectorsOptions).Invoke(parseResult));
		selectors.Add(selectorsOptions.TargetId);
		root.Add(selectors);
		var screenshot = CreateHandledCommand("screenshot", "Capture the target window or element.", parseResult => new ScreenshotCommandHandler(commonOptions, screenshotOptions).Invoke(parseResult));
		screenshot.Add(screenshotOptions.TargetId);
		screenshot.Add(screenshotOptions.ImageFormat);
		screenshot.Add(screenshotOptions.OutputPath);
		screenshot.Add(screenshotOptions.IncludeBase64);
		root.Add(screenshot);
		var wait = CreateHandledCommand("wait", "Wait for an element to appear or change.", parseResult => new WaitCommandHandler(commonOptions, waitOptions).Invoke(parseResult));
		wait.Add(waitOptions.Type);
		wait.Add(waitOptions.TypeContains);
		wait.Add(waitOptions.Name);
		wait.Add(waitOptions.AutomationId);
		wait.Add(waitOptions.Text);
		wait.Add(waitOptions.PropertyEquals);
		wait.Add(waitOptions.PropertyContains);
		wait.Add(waitOptions.PropertyRegex);
		wait.Add(waitOptions.Visible);
		wait.Add(waitOptions.Enabled);
		wait.Add(waitOptions.CaseSensitive);
		wait.Add(waitOptions.IntervalMs);
		wait.Add(waitOptions.MatchCount);
		wait.Add(waitOptions.RequireMatch);
		root.Add(wait);
		root.Add(stream);
		var click = CreateHandledCommand("click", "Click a resolved target element.", parseResult => new ClickCommandHandler(commonOptions, clickOptions).Invoke(parseResult));
		AddElementSelectorOptions(click, clickOptions.Selector);
		click.Add(clickOptions.Button);
		click.Add(clickOptions.Double);
		root.Add(click);

		var focus = CreateHandledCommand("focus", "Move keyboard focus to a target element.", parseResult => new FocusCommandHandler(commonOptions, focusOptions).Invoke(parseResult));
		AddElementSelectorOptions(focus, focusOptions.Selector);
		root.Add(focus);

		var type = CreateHandledCommand("type", "Type text into a target or foreground window.", parseResult => new TypeCommandHandler(commonOptions, typeOptions).Invoke(parseResult));
		AddElementSelectorOptions(type, typeOptions.Selector, includeText: false);
		type.Add(typeOptions.Text);
		type.Add(typeOptions.ClearFirst);
		root.Add(type);

		var key = CreateHandledCommand("key", "Send physical key presses to the target.", parseResult => new KeyCommandHandler(commonOptions, keyOptions).Invoke(parseResult));
		key.Add(keyOptions.Keys);
		key.Add(keyOptions.Foreground);
		key.Add(keyOptions.DelayMs);
		root.Add(key);
		var set = CreateHandledCommand("set", "Set a target element property.", parseResult => new SetCommandHandler(commonOptions, setOptions).Invoke(parseResult));
		AddElementSelectorOptions(set, setOptions.Selector);
		set.Add(setOptions.Property);
		set.Add(setOptions.Value);
		root.Add(set);

		var raise = CreateHandledCommand("raise", "Raise an allow-listed routed event.", parseResult => new RaiseCommandHandler(commonOptions, raiseOptions).Invoke(parseResult));
		AddElementSelectorOptions(raise, raiseOptions.Selector);
		raise.Add(raiseOptions.EventName);
		root.Add(raise);

		var invoke = CreateHandledCommand("invoke", "Invoke an allow-listed target operation.", parseResult => new InvokeCommandHandler(commonOptions, invokeOptions).Invoke(parseResult));
		AddElementSelectorOptions(invoke, invokeOptions.Selector);
		invoke.Add(invokeOptions.Operation);
		invoke.Add(invokeOptions.Code);
		root.Add(invoke);

		return new CliRootCommandDefinition(root, commonOptions, processesOptions, treeOptions, findOptions, nodeOptions, propsOptions, selectorsOptions, screenshotOptions, waitOptions, streamOptions, clickOptions, focusOptions, typeOptions, keyOptions, setOptions, raiseOptions, invokeOptions);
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

	private static Command CreateStreamCommand(string name, string description, CliCommonOptions commonOptions, CliStreamOptions streamOptions)
	{
		var command = CreateHandledCommand(name, description, parseResult => new StreamCommandHandler(commonOptions, streamOptions, $"stream {name}", name).Invoke(parseResult));
		command.Add(streamOptions.DurationMs);
		command.Add(streamOptions.IntervalMs);
		command.Add(streamOptions.Properties);
		command.Add(streamOptions.TargetId);
		command.Add(streamOptions.ImageFormat);
		return command;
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
		var allowArbitraryInvoke = CreateOption<bool>("--allow-arbitrary-invoke", "Allow advanced arbitrary invoke expressions.");
		var after = CreateOption<string>("--after", "Snapshot to include after an action: none, target, or tree.");

		timeoutMs.DefaultValueFactory = _ => 10000;
		format.DefaultValueFactory = _ => "json";
		format.AcceptOnlyFromAmong("json", "text");
		after.DefaultValueFactory = _ => "none";
		after.AcceptOnlyFromAmong("none", "target", "tree");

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
			allowActions,
			allowArbitraryInvoke,
			after);
	}

	private static CliProcessesOptions CreateProcessesOptions()
	{
		return new CliProcessesOptions(
			CreateOption<string?>("--name", "Filter by process name or window title."),
			CreateOption<bool>("--show-all", "Show all processes instead of only likely WPF processes."));
	}

	private static CliTreeOptions CreateTreeOptions()
	{
		var shape = CreateOption<string>("--shape", "Tree output shape: flat or nested.");
		shape.DefaultValueFactory = _ => "flat";
		shape.AcceptOnlyFromAmong("flat", "nested");

		var maxDepth = CreateOption<int>("--max-depth", "Maximum depth to include. Use -1 for unlimited.");
		maxDepth.DefaultValueFactory = _ => -1;

		var limit = CreateOption<int>("--limit", "Maximum number of nodes to return.");
		limit.DefaultValueFactory = _ => 1000;

		var properties = CreateOption<string>("--props", "Comma-separated property names to request.");
		properties.DefaultValueFactory = _ => string.Join(",", TreeCommandHandler.DefaultPropertyNames);

		return new CliTreeOptions(
			shape,
			CreateOption<string?>("--root", "Optional TargetId to use as the tree root."),
			maxDepth,
			limit,
			properties,
			CreateOption<bool>("--include-path", "Include generated ancestry path strings."),
			CreateOption<bool>("--include-hidden", "Include nodes with IsVisible=false."));
	}

	private static CliFindOptions CreateFindOptions()
	{
		var limit = CreateOption<int>("--limit", "Maximum number of matches to return.");
		limit.DefaultValueFactory = _ => 50;

		var include = CreateOption<string>("--include", "Comma-separated extras: path,properties.");
		include.DefaultValueFactory = _ => "path,properties";

		return new CliFindOptions(
			CreateOption<string?>("--type", "Match exact WPF type name."),
			CreateOption<string?>("--type-contains", "Match WPF type name substring."),
			CreateOption<string?>("--name", "Match Name or AutomationProperties.Name."),
			CreateOption<string?>("--automation-id", "Match AutomationProperties.AutomationId."),
			CreateOption<string?>("--text", "Match Text or Content."),
			CreateOption<string?>("--prop", "Semicolon-separated exact property filters, e.g. Name=Save;IsEnabled=true."),
			CreateOption<string?>("--contains", "Semicolon-separated property contains filters, e.g. Text=Save."),
			CreateOption<string?>("--regex", "Semicolon-separated property regex filters, e.g. Name=^Save."),
			CreateOption<bool>("--visible", "Require IsVisible=true."),
			CreateOption<bool>("--enabled", "Require IsEnabled=true."),
			CreateOption<bool>("--case-sensitive", "Use case-sensitive string matching."),
			limit,
			include,
			CreateOption<bool>("--require-match", "Return no-match when no nodes match."));
	}

	private static CliNodeOptions CreateNodeOptions()
	{
		var properties = CreateOption<string>("--props", "Comma-separated property names, `default`, or `none`.");
		properties.DefaultValueFactory = _ => "default";

		var subtreeDepth = CreateOption<int?>("--subtree-depth", "Include descendants up to this depth.");

		return new CliNodeOptions(
			CreateOption<string?>("--target-id", "TargetId of the node to return."),
			properties,
			CreateOption<bool>("--ancestors", "Include ancestor nodes."),
			CreateOption<bool>("--children", "Include immediate child nodes."),
			CreateOption<bool>("--subtree", "Include descendant nodes."),
			subtreeDepth);
	}

	private static CliPropsOptions CreatePropsOptions()
	{
		var properties = CreateOption<string>("--props", "Comma-separated property names to return.");
		properties.DefaultValueFactory = _ => string.Join(",", TreeCommandHandler.DefaultPropertyNames);

		return new CliPropsOptions(
			CreateOption<string?>("--target-id", "TargetId of the node to inspect."),
			properties);
	}

	private static CliSelectorsOptions CreateSelectorsOptions()
	{
		return new CliSelectorsOptions(CreateOption<string?>("--target-id", "TargetId of the node to inspect."));
	}

	private static CliScreenshotOptions CreateScreenshotOptions()
	{
		var imageFormat = CreateOption<string>("--image-format", "Image format: png, jpg, jpeg, bmp, or gif.");
		imageFormat.DefaultValueFactory = _ => "png";
		imageFormat.AcceptOnlyFromAmong("png", "jpg", "jpeg", "bmp", "gif");

		return new CliScreenshotOptions(
			CreateOption<string?>("--target-id", "Optional TargetId of the element to capture."),
			imageFormat,
			CreateOption<string?>("--out", "Optional file path to write."),
			CreateOption<bool>("--base64", "Include base64 image bytes in JSON output."));
	}

	private static CliWaitOptions CreateWaitOptions()
	{
		var intervalMs = CreateOption<int>("--interval-ms", "Polling interval in milliseconds.");
		intervalMs.DefaultValueFactory = _ => 250;

		var matchCount = CreateOption<int>("--match-count", "Required number of matching nodes.");
		matchCount.DefaultValueFactory = _ => 1;

		return new CliWaitOptions(
			CreateOption<string?>("--type", "Match exact WPF type name."),
			CreateOption<string?>("--type-contains", "Match WPF type name substring."),
			CreateOption<string?>("--name", "Match Name or AutomationProperties.Name."),
			CreateOption<string?>("--automation-id", "Match AutomationProperties.AutomationId."),
			CreateOption<string?>("--text", "Match Text or Content."),
			CreateOption<string?>("--prop", "Semicolon-separated exact property filters, e.g. Name=Save;IsEnabled=true."),
			CreateOption<string?>("--contains", "Semicolon-separated property contains filters, e.g. Text=Save."),
			CreateOption<string?>("--regex", "Semicolon-separated property regex filters, e.g. Name=^Save."),
			CreateOption<bool>("--visible", "Require IsVisible=true."),
			CreateOption<bool>("--enabled", "Require IsEnabled=true."),
			CreateOption<bool>("--case-sensitive", "Use case-sensitive string matching."),
			intervalMs,
			matchCount,
			CreateOption<bool>("--require-match", "Return no-match when the wait times out."));
	}

	private static CliStreamOptions CreateStreamOptions()
	{
		var durationMs = CreateOption<int>("--duration-ms", "Maximum stream duration in milliseconds. Use 0 to run until canceled.");
		durationMs.DefaultValueFactory = _ => 0;

		var intervalMs = CreateOption<int>("--interval-ms", "Streaming interval in milliseconds.");
		intervalMs.DefaultValueFactory = _ => 1_000;

		var properties = CreateOption<string>("--props", "Comma-separated visual tree property names.");
		properties.DefaultValueFactory = _ => string.Join(",", TreeCommandHandler.DefaultPropertyNames);

		var imageFormat = CreateOption<string>("--image-format", "Screenshot stream image format: png, jpg, jpeg, bmp, or gif.");
		imageFormat.DefaultValueFactory = _ => "png";
		imageFormat.AcceptOnlyFromAmong("png", "jpg", "jpeg", "bmp", "gif");

		return new CliStreamOptions(
			durationMs,
			intervalMs,
			properties,
			CreateOption<string?>("--target-id", "Optional TargetId for element-specific screenshot streaming."),
			imageFormat);
	}

	private static CliClickOptions CreateClickOptions()
	{
		var button = CreateOption<string>("--button", "Mouse button: left or right.");
		button.DefaultValueFactory = _ => "Left";
		button.AcceptOnlyFromAmong("left", "right", "Left", "Right");

		return new CliClickOptions(
			CreateElementSelectorOptions("TargetId of the element to click."),
			button,
			CreateOption<bool>("--double", "Send a double-click routed event."));
	}

	private static CliFocusOptions CreateFocusOptions()
	{
		return new CliFocusOptions(CreateElementSelectorOptions("TargetId of the element to focus."));
	}

	private static CliTypeOptions CreateTypeOptions()
	{
		return new CliTypeOptions(
			CreateElementSelectorOptions("Optional TargetId to focus before typing."),
			CreateOption<string?>("--text", "Text to type."),
			CreateOption<bool>("--clear-first", "Clear the target text before typing."));
	}

	private static CliKeyOptions CreateKeyOptions()
	{
		var foreground = CreateOption<bool>("--foreground", "Bring the target main window to foreground first.");
		foreground.DefaultValueFactory = _ => true;

		var delayMs = CreateOption<int>("--delay-ms", "Delay between sequential key groups.");
		delayMs.DefaultValueFactory = _ => 50;

		return new CliKeyOptions(
			CreateOption<string?>("--keys", "Comma-separated key groups. Use plus signs for held modifiers."),
			foreground,
			delayMs);
	}

	private static CliSetOptions CreateSetOptions()
	{
		return new CliSetOptions(
			CreateElementSelectorOptions("TargetId of the element to modify."),
			CreateOption<string?>("--property", "Property name to set."),
			CreateOption<string?>("--value", "String value to assign."));
	}

	private static CliRaiseOptions CreateRaiseOptions()
	{
		return new CliRaiseOptions(
			CreateElementSelectorOptions("TargetId of the element to raise on."),
			CreateOption<string?>("--event", "Allow-listed routed event name."));
	}

	private static CliInvokeOptions CreateInvokeOptions()
	{
		return new CliInvokeOptions(
			CreateElementSelectorOptions("TargetId of the element to invoke on."),
			CreateOption<string?>("--operation", "Allow-listed operation name."),
			CreateOption<string?>("--code", "Advanced arbitrary invoke expression payload."));
	}

	private static CliElementSelectorOptions CreateElementSelectorOptions(string targetIdDescription)
	{
		return new CliElementSelectorOptions(
			CreateOption<string?>("--target-id", targetIdDescription),
			CreateOption<string?>("--type", "Match exact WPF type name."),
			CreateOption<string?>("--type-contains", "Match WPF type name substring."),
			CreateOption<string?>("--name", "Match Name or AutomationProperties.Name."),
			CreateOption<string?>("--automation-id", "Match AutomationProperties.AutomationId."),
			CreateOption<string?>("--text", "Match Text or Content."),
			CreateOption<string?>("--prop", "Semicolon-separated exact property filters, e.g. Name=Save;IsEnabled=true."),
			CreateOption<string?>("--contains", "Semicolon-separated property contains filters, e.g. Text=Save."),
			CreateOption<string?>("--regex", "Semicolon-separated property regex filters, e.g. Name=^Save."),
			CreateOption<bool>("--case-sensitive", "Use case-sensitive string matching."),
			CreateOption<bool>("--first", "Use the first matching element."),
			CreateOption<int?>("--index", "Use a zero-based match index."),
			CreateOption<bool>("--require-visible", "Require IsVisible=true."),
			CreateOption<bool>("--require-enabled", "Require IsEnabled=true."));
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
		root.Add(commonOptions.AllowArbitraryInvoke);
		root.Add(commonOptions.After);
	}

	private static void AddElementSelectorOptions(Command command, CliElementSelectorOptions options, bool includeText = true)
	{
		command.Add(options.TargetId);
		command.Add(options.Type);
		command.Add(options.TypeContains);
		command.Add(options.Name);
		command.Add(options.AutomationId);
		if (includeText)
			command.Add(options.Text);

		command.Add(options.PropertyEquals);
		command.Add(options.PropertyContains);
		command.Add(options.PropertyRegex);
		command.Add(options.CaseSensitive);
		command.Add(options.First);
		command.Add(options.Index);
		command.Add(options.RequireVisible);
		command.Add(options.RequireEnabled);
	}
}

public sealed record CliRootCommandDefinition(
	RootCommand Root,
	CliCommonOptions Options,
	CliProcessesOptions ProcessesOptions,
	CliTreeOptions TreeOptions,
	CliFindOptions FindOptions,
	CliNodeOptions NodeOptions,
	CliPropsOptions PropsOptions,
	CliSelectorsOptions SelectorsOptions,
	CliScreenshotOptions ScreenshotOptions,
	CliWaitOptions WaitOptions,
	CliStreamOptions StreamOptions,
	CliClickOptions ClickOptions,
	CliFocusOptions FocusOptions,
	CliTypeOptions TypeOptions,
	CliKeyOptions KeyOptions,
	CliSetOptions SetOptions,
	CliRaiseOptions RaiseOptions,
	CliInvokeOptions InvokeOptions);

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
	Option<bool> AllowActions,
	Option<bool> AllowArbitraryInvoke,
	Option<string> After);

public sealed record CliProcessesOptions(Option<string?> Name, Option<bool> ShowAll);

public sealed record CliTreeOptions(
	Option<string> Shape,
	Option<string?> Root,
	Option<int> MaxDepth,
	Option<int> Limit,
	Option<string> Properties,
	Option<bool> IncludePath,
	Option<bool> IncludeHidden);

public sealed record CliFindOptions(
	Option<string?> Type,
	Option<string?> TypeContains,
	Option<string?> Name,
	Option<string?> AutomationId,
	Option<string?> Text,
	Option<string?> PropertyEquals,
	Option<string?> PropertyContains,
	Option<string?> PropertyRegex,
	Option<bool> Visible,
	Option<bool> Enabled,
	Option<bool> CaseSensitive,
	Option<int> Limit,
	Option<string> Include,
	Option<bool> RequireMatch);

public sealed record CliNodeOptions(
	Option<string?> TargetId,
	Option<string> Properties,
	Option<bool> Ancestors,
	Option<bool> Children,
	Option<bool> Subtree,
	Option<int?> SubtreeDepth);

public sealed record CliPropsOptions(Option<string?> TargetId, Option<string> Properties);

public sealed record CliSelectorsOptions(Option<string?> TargetId);

public sealed record CliScreenshotOptions(
	Option<string?> TargetId,
	Option<string> ImageFormat,
	Option<string?> OutputPath,
	Option<bool> IncludeBase64);

public sealed record CliWaitOptions(
	Option<string?> Type,
	Option<string?> TypeContains,
	Option<string?> Name,
	Option<string?> AutomationId,
	Option<string?> Text,
	Option<string?> PropertyEquals,
	Option<string?> PropertyContains,
	Option<string?> PropertyRegex,
	Option<bool> Visible,
	Option<bool> Enabled,
	Option<bool> CaseSensitive,
	Option<int> IntervalMs,
	Option<int> MatchCount,
	Option<bool> RequireMatch);

public sealed record CliStreamOptions(
	Option<int> DurationMs,
	Option<int> IntervalMs,
	Option<string> Properties,
	Option<string?> TargetId,
	Option<string> ImageFormat);

public sealed record CliElementSelectorOptions(
	Option<string?> TargetId,
	Option<string?> Type,
	Option<string?> TypeContains,
	Option<string?> Name,
	Option<string?> AutomationId,
	Option<string?> Text,
	Option<string?> PropertyEquals,
	Option<string?> PropertyContains,
	Option<string?> PropertyRegex,
	Option<bool> CaseSensitive,
	Option<bool> First,
	Option<int?> Index,
	Option<bool> RequireVisible,
	Option<bool> RequireEnabled);

public sealed record CliClickOptions(CliElementSelectorOptions Selector, Option<string> Button, Option<bool> Double);

public sealed record CliFocusOptions(CliElementSelectorOptions Selector);

public sealed record CliTypeOptions(CliElementSelectorOptions Selector, Option<string?> Text, Option<bool> ClearFirst);

public sealed record CliKeyOptions(Option<string?> Keys, Option<bool> Foreground, Option<int> DelayMs);

public sealed record CliSetOptions(CliElementSelectorOptions Selector, Option<string?> Property, Option<string?> Value);

public sealed record CliRaiseOptions(CliElementSelectorOptions Selector, Option<string?> EventName);

public sealed record CliInvokeOptions(CliElementSelectorOptions Selector, Option<string?> Operation, Option<string?> Code);
