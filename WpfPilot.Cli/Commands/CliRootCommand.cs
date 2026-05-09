namespace WpfPilot.Cli.Commands;

using System;
using System.CommandLine;
using WpfPilot.Cli.Configuration;

public static class CliRootCommand
{
	public static CliRootCommandDefinition Create()
	{
		return Create(CliDefaults.CreateBuiltIn());
	}

	public static CliRootCommandDefinition Create(CliDefaults defaults)
	{
		return Create(defaults, CliDefaultsStore.DefaultPath);
	}

	public static CliRootCommandDefinition Create(CliDefaults defaults, string defaultsPath)
	{
		_ = defaults ?? throw new ArgumentNullException(nameof(defaults));
		_ = defaultsPath ?? throw new ArgumentNullException(nameof(defaultsPath));

		var commonOptions = CreateCommonOptions(defaults.Common);
		var configOptions = CreateConfigOptions();
		var processesOptions = CreateProcessesOptions(defaults.Commands.Processes);
		var treeOptions = CreateTreeOptions(defaults.Commands.Tree);
		var findOptions = CreateFindOptions(defaults.Commands.Find);
		var nodeOptions = CreateNodeOptions(defaults.Commands.Node);
		var propsOptions = CreatePropsOptions(defaults.Commands.Props);
		var selectorsOptions = CreateSelectorsOptions(defaults.Commands.Selectors);
		var screenshotOptions = CreateScreenshotOptions(defaults.Commands.Screenshot);
		var waitOptions = CreateWaitOptions(defaults.Commands.Wait);
		var streamOptions = CreateStreamOptions(defaults.Commands.Stream);
		var clickOptions = CreateClickOptions(defaults.Commands.Click);
		var focusOptions = CreateFocusOptions(defaults.Commands.Focus);
		var typeOptions = CreateTypeOptions(defaults.Commands.Type);
		var keyOptions = CreateKeyOptions(defaults.Commands.Key);
		var setOptions = CreateSetOptions(defaults.Commands.Set);
		var raiseOptions = CreateRaiseOptions(defaults.Commands.Raise);
		var invokeOptions = CreateInvokeOptions(defaults.Commands.Invoke);
		var root = new RootCommand("Inspect and interact with WPF applications through WpfPilot.");
		root.SetAction(_ => 0);
		AddCommonOptions(root, commonOptions);

		var config = CreateCommand("config", "Read and edit WpfPilot.Cli defaults.");
		var configGet = CreateCommand("get", "Read the defaults document or one config value.");
		configGet.Add(configOptions.GetPath);
		configGet.SetAction(parseResult => new ConfigCommandHandler(commonOptions, configOptions, defaultsPath).Get(parseResult));
		config.Add(configGet);

		var configSet = CreateCommand("set", "Set one config value.");
		configSet.Add(configOptions.SetPath);
		configSet.Add(configOptions.SetValue);
		configSet.Add(configOptions.SetJson);
		configSet.SetAction(parseResult => new ConfigCommandHandler(commonOptions, configOptions, defaultsPath).Set(parseResult));
		config.Add(configSet);

		var configClear = CreateCommand("clear", "Restore one config value to its built-in default.");
		configClear.Add(configOptions.ClearPath);
		configClear.SetAction(parseResult => new ConfigCommandHandler(commonOptions, configOptions, defaultsPath).Clear(parseResult));
		config.Add(configClear);

		var configReset = CreateCommand("reset", "Rewrite the defaults file with built-in defaults.");
		configReset.Add(configOptions.ResetYes);
		configReset.SetAction(parseResult => new ConfigCommandHandler(commonOptions, configOptions, defaultsPath).Reset(parseResult));
		config.Add(configReset);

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

		root.Add(config);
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
		tree.Add(treeOptions.TypeNames);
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

		return new CliRootCommandDefinition(root, commonOptions, configOptions, processesOptions, treeOptions, findOptions, nodeOptions, propsOptions, selectorsOptions, screenshotOptions, waitOptions, streamOptions, clickOptions, focusOptions, typeOptions, keyOptions, setOptions, raiseOptions, invokeOptions);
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

	private static CliCommonOptions CreateCommonOptions(CliCommonDefaults defaults)
	{
		var processId = CreateOption<int?>("--pid", "Target process ID.", defaults.Pid);
		var processName = CreateOption<string?>("--process", "Target process name.", defaults.Process);
		var windowTitle = CreateOption<string?>("--window-title", "Target main window title substring.", defaults.WindowTitle);
		var timeoutMs = CreateOption<int>("--timeout-ms", "Command timeout in milliseconds.", defaults.TimeoutMs);
		var format = CreateOption<string>("--format", "Output format.", defaults.Format);
		var pretty = CreateBoolOption("--pretty", "Pretty-print JSON output.", defaults.Pretty);
		var hideEmpty = CreateBoolOption("--hide-empty", "Hide null and empty JSON properties.", defaults.HideEmpty);
		var useShortIds = CreateBoolOption("--use-short-ids", "Use 8-character TargetId suffixes in output and input resolution.", defaults.UseShortIds);
		var debug = CreateBoolOption("--debug", "Include diagnostic details.", defaults.Debug);
		var noInject = CreateBoolOption("--no-inject", "Fail if the reusable payload pipe is not already active.", defaults.NoInject);
		var pipeId = CreateOption<string?>("--pipe-id", "Optional custom reusable pipe identity.", defaults.PipeId);
		var allowActions = CreateBoolOption("--allow-actions", "Allow mutating action commands when strict mode is enabled.", defaults.AllowActions);
		var allowArbitraryInvoke = CreateBoolOption("--allow-arbitrary-invoke", "Allow advanced arbitrary invoke expressions.", defaults.AllowArbitraryInvoke);
		var after = CreateOption<string>("--after", "Snapshot to include after an action: none, target, or tree.", defaults.After);

		format.AcceptOnlyFromAmong("json", "text");
		after.AcceptOnlyFromAmong("none", "target", "tree");

		return new CliCommonOptions(
			processId,
			processName,
			windowTitle,
			timeoutMs,
			format,
			pretty,
			hideEmpty,
			useShortIds,
			debug,
			noInject,
			pipeId,
			allowActions,
			allowArbitraryInvoke,
			after);
	}

	private static CliConfigOptions CreateConfigOptions()
	{
		return new CliConfigOptions(
			CreateArgument<string?>("path", "Optional dot-separated config path.", ArgumentArity.ZeroOrOne),
			CreateArgument<string>("path", "Dot-separated config path.", ArgumentArity.ExactlyOne),
			CreateArgument<string>("value", "Value to assign.", ArgumentArity.ExactlyOne),
			CreateBoolOption("--json", "Parse the value as JSON.", defaultValue: false),
			CreateArgument<string>("path", "Dot-separated config path.", ArgumentArity.ExactlyOne),
			CreateBoolOption("--yes", "Confirm resetting the defaults file.", defaultValue: false));
	}

	private static Argument<T> CreateArgument<T>(string name, string description, ArgumentArity arity)
	{
		return new Argument<T>(name)
		{
			Description = description,
			Arity = arity,
		};
	}

	private static CliProcessesOptions CreateProcessesOptions(CliProcessesDefaults defaults)
	{
		return new CliProcessesOptions(
			CreateOption<string?>("--name", "Filter by process name or window title.", defaults.Name),
			CreateBoolOption("--show-all", "Show all processes instead of only likely WPF processes.", defaults.ShowAll));
	}

	private static CliTreeOptions CreateTreeOptions(CliTreeDefaults defaults)
	{
		var shape = CreateOption<string>("--shape", "Tree output shape: flat or nested.", defaults.Shape);
		shape.AcceptOnlyFromAmong("flat", "nested");

		var maxDepth = CreateOption<int>("--max-depth", "Maximum depth to include. Use -1 for unlimited.", defaults.MaxDepth);
		var limit = CreateOption<int>("--limit", "Maximum number of nodes to return.", defaults.Limit);
		var properties = CreateOption<string>("--props", "Comma-separated property names to request.", JoinCsv(defaults.Props));
		var typeNames = CreateOption<string?>("--type-names", "Comma-separated WPF type names to include, e.g. Button,TextBlock,TextBox,MenuItem.", defaults.TypeNames is null ? null : JoinCsv(defaults.TypeNames));

		return new CliTreeOptions(
			shape,
			CreateOption<string?>("--root", "Optional TargetId to use as the tree root.", defaults.Root),
			maxDepth,
			limit,
			properties,
			typeNames,
			CreateBoolOption("--include-path", "Include generated ancestry path strings.", defaults.IncludePath),
			CreateBoolOption("--include-hidden", "Include nodes with IsVisible=false.", defaults.IncludeHidden));
	}

	private static CliFindOptions CreateFindOptions(CliFindDefaults defaults)
	{
		var limit = CreateOption<int>("--limit", "Maximum number of matches to return.", defaults.Limit);
		var include = CreateOption<string>("--include", "Comma-separated extras: path,properties.", JoinCsv(defaults.Include));

		return new CliFindOptions(
			CreateOption<string?>("--type", "Match exact WPF type name.", defaults.Type),
			CreateOption<string?>("--type-contains", "Match WPF type name substring.", defaults.TypeContains),
			CreateOption<string?>("--name", "Match Name or AutomationProperties.Name.", defaults.Name),
			CreateOption<string?>("--automation-id", "Match AutomationProperties.AutomationId.", defaults.AutomationId),
			CreateOption<string?>("--text", "Match Text or Content.", defaults.Text),
			CreateOption<string?>("--prop", "Semicolon-separated exact property filters, e.g. Name=Save;IsEnabled=true.", defaults.PropertyEquals),
			CreateOption<string?>("--contains", "Semicolon-separated property contains filters, e.g. Text=Save.", defaults.PropertyContains),
			CreateOption<string?>("--regex", "Semicolon-separated property regex filters, e.g. Name=^Save.", defaults.PropertyRegex),
			CreateBoolOption("--visible", "Require IsVisible=true.", defaults.Visible),
			CreateBoolOption("--enabled", "Require IsEnabled=true.", defaults.Enabled),
			CreateBoolOption("--case-sensitive", "Use case-sensitive string matching.", defaults.CaseSensitive),
			limit,
			include,
			CreateBoolOption("--require-match", "Return no-match when no nodes match.", defaults.RequireMatch));
	}

	private static CliNodeOptions CreateNodeOptions(CliNodeDefaults defaults)
	{
		var properties = CreateOption<string>("--props", "Comma-separated property names, `default`, or `none`.", defaults.Props);
		var subtreeDepth = CreateOption<int?>("--subtree-depth", "Include descendants up to this depth.", defaults.SubtreeDepth);

		return new CliNodeOptions(
			CreateOption<string?>("--target-id", "TargetId of the node to return.", defaults.TargetId),
			properties,
			CreateBoolOption("--ancestors", "Include ancestor nodes.", defaults.Ancestors),
			CreateBoolOption("--children", "Include immediate child nodes.", defaults.Children),
			CreateBoolOption("--subtree", "Include descendant nodes.", defaults.Subtree),
			subtreeDepth);
	}

	private static CliPropsOptions CreatePropsOptions(CliPropsDefaults defaults)
	{
		var properties = CreateOption<string>("--props", "Comma-separated property names to return.", JoinCsv(defaults.Props));

		return new CliPropsOptions(
			CreateOption<string?>("--target-id", "TargetId of the node to inspect.", defaults.TargetId),
			properties);
	}

	private static CliSelectorsOptions CreateSelectorsOptions(CliSelectorsDefaults defaults)
	{
		return new CliSelectorsOptions(CreateOption<string?>("--target-id", "TargetId of the node to inspect.", defaults.TargetId));
	}

	private static CliScreenshotOptions CreateScreenshotOptions(CliScreenshotDefaults defaults)
	{
		var imageFormat = CreateOption<string>("--image-format", "Image format: png, jpg, jpeg, bmp, or gif.", defaults.ImageFormat);
		imageFormat.AcceptOnlyFromAmong("png", "jpg", "jpeg", "bmp", "gif");

		return new CliScreenshotOptions(
			CreateOption<string?>("--target-id", "Optional TargetId of the element to capture.", defaults.TargetId),
			imageFormat,
			CreateOption<string?>("--out", "Optional file path to write.", defaults.OutputPath),
			CreateBoolOption("--base64", "Include base64 image bytes in JSON output.", defaults.Base64));
	}

	private static CliWaitOptions CreateWaitOptions(CliWaitDefaults defaults)
	{
		var intervalMs = CreateOption<int>("--interval-ms", "Polling interval in milliseconds.", defaults.IntervalMs);
		var matchCount = CreateOption<int>("--match-count", "Required number of matching nodes.", defaults.MatchCount);

		return new CliWaitOptions(
			CreateOption<string?>("--type", "Match exact WPF type name.", defaults.Type),
			CreateOption<string?>("--type-contains", "Match WPF type name substring.", defaults.TypeContains),
			CreateOption<string?>("--name", "Match Name or AutomationProperties.Name.", defaults.Name),
			CreateOption<string?>("--automation-id", "Match AutomationProperties.AutomationId.", defaults.AutomationId),
			CreateOption<string?>("--text", "Match Text or Content.", defaults.Text),
			CreateOption<string?>("--prop", "Semicolon-separated exact property filters, e.g. Name=Save;IsEnabled=true.", defaults.PropertyEquals),
			CreateOption<string?>("--contains", "Semicolon-separated property contains filters, e.g. Text=Save.", defaults.PropertyContains),
			CreateOption<string?>("--regex", "Semicolon-separated property regex filters, e.g. Name=^Save.", defaults.PropertyRegex),
			CreateBoolOption("--visible", "Require IsVisible=true.", defaults.Visible),
			CreateBoolOption("--enabled", "Require IsEnabled=true.", defaults.Enabled),
			CreateBoolOption("--case-sensitive", "Use case-sensitive string matching.", defaults.CaseSensitive),
			intervalMs,
			matchCount,
			CreateBoolOption("--require-match", "Return no-match when the wait times out.", defaults.RequireMatch));
	}

	private static CliStreamOptions CreateStreamOptions(CliStreamDefaults defaults)
	{
		var durationMs = CreateOption<int>("--duration-ms", "Maximum stream duration in milliseconds. Use 0 to run until canceled.", defaults.DurationMs);
		var intervalMs = CreateOption<int>("--interval-ms", "Streaming interval in milliseconds.", defaults.IntervalMs);
		var properties = CreateOption<string>("--props", "Comma-separated visual tree property names.", JoinCsv(defaults.Props));

		var imageFormat = CreateOption<string>("--image-format", "Screenshot stream image format: png, jpg, jpeg, bmp, or gif.", defaults.ImageFormat);
		imageFormat.AcceptOnlyFromAmong("png", "jpg", "jpeg", "bmp", "gif");

		return new CliStreamOptions(
			durationMs,
			intervalMs,
			properties,
			CreateOption<string?>("--target-id", "Optional TargetId for element-specific screenshot streaming.", defaults.TargetId),
			imageFormat);
	}

	private static CliClickOptions CreateClickOptions(CliClickDefaults defaults)
	{
		var button = CreateOption<string>("--button", "Mouse button: left or right.", defaults.Button);
		button.AcceptOnlyFromAmong("left", "right", "Left", "Right");

		return new CliClickOptions(
			CreateElementSelectorOptions("TargetId of the element to click.", defaults.Selector),
			button,
			CreateBoolOption("--double", "Send a double-click routed event.", defaults.Double));
	}

	private static CliFocusOptions CreateFocusOptions(CliFocusDefaults defaults)
	{
		return new CliFocusOptions(CreateElementSelectorOptions("TargetId of the element to focus.", defaults.Selector));
	}

	private static CliTypeOptions CreateTypeOptions(CliTypeDefaults defaults)
	{
		return new CliTypeOptions(
			CreateElementSelectorOptions("Optional TargetId to focus before typing.", defaults.Selector),
			CreateOption<string?>("--text", "Text to type.", defaults.Text),
			CreateBoolOption("--clear-first", "Clear the target text before typing.", defaults.ClearFirst));
	}

	private static CliKeyOptions CreateKeyOptions(CliKeyDefaults defaults)
	{
		var foreground = CreateBoolOption("--foreground", "Bring the target main window to foreground first.", defaults.Foreground);
		var delayMs = CreateOption<int>("--delay-ms", "Delay between sequential key groups.", defaults.DelayMs);

		return new CliKeyOptions(
			CreateOption<string?>("--keys", "Comma-separated key groups. Use plus signs for held modifiers.", defaults.Keys),
			foreground,
			delayMs);
	}

	private static CliSetOptions CreateSetOptions(CliSetDefaults defaults)
	{
		return new CliSetOptions(
			CreateElementSelectorOptions("TargetId of the element to modify.", defaults.Selector),
			CreateOption<string?>("--property", "Property name to set.", defaults.Property),
			CreateOption<string?>("--value", "String value to assign.", defaults.Value));
	}

	private static CliRaiseOptions CreateRaiseOptions(CliRaiseDefaults defaults)
	{
		return new CliRaiseOptions(
			CreateElementSelectorOptions("TargetId of the element to raise on.", defaults.Selector),
			CreateOption<string?>("--event", "Allow-listed routed event name.", defaults.Event));
	}

	private static CliInvokeOptions CreateInvokeOptions(CliInvokeDefaults defaults)
	{
		return new CliInvokeOptions(
			CreateElementSelectorOptions("TargetId of the element to invoke on.", defaults.Selector),
			CreateOption<string?>("--operation", "Allow-listed operation name.", defaults.Operation),
			CreateOption<string?>("--code", "Advanced arbitrary invoke expression payload.", defaults.Code));
	}

	private static CliElementSelectorOptions CreateElementSelectorOptions(string targetIdDescription, CliElementSelectorDefaults defaults)
	{
		return new CliElementSelectorOptions(
			CreateOption<string?>("--target-id", targetIdDescription, defaults.TargetId),
			CreateOption<string?>("--type", "Match exact WPF type name.", defaults.Type),
			CreateOption<string?>("--type-contains", "Match WPF type name substring.", defaults.TypeContains),
			CreateOption<string?>("--name", "Match Name or AutomationProperties.Name.", defaults.Name),
			CreateOption<string?>("--automation-id", "Match AutomationProperties.AutomationId.", defaults.AutomationId),
			CreateOption<string?>("--text", "Match Text or Content.", defaults.Text),
			CreateOption<string?>("--prop", "Semicolon-separated exact property filters, e.g. Name=Save;IsEnabled=true.", defaults.PropertyEquals),
			CreateOption<string?>("--contains", "Semicolon-separated property contains filters, e.g. Text=Save.", defaults.PropertyContains),
			CreateOption<string?>("--regex", "Semicolon-separated property regex filters, e.g. Name=^Save.", defaults.PropertyRegex),
			CreateBoolOption("--case-sensitive", "Use case-sensitive string matching.", defaults.CaseSensitive),
			CreateBoolOption("--first", "Use the first matching element.", defaults.First),
			CreateOption<int?>("--index", "Use a zero-based match index.", defaults.Index),
			CreateBoolOption("--require-visible", "Require IsVisible=true.", defaults.RequireVisible),
			CreateBoolOption("--require-enabled", "Require IsEnabled=true.", defaults.RequireEnabled));
	}

	private static CliElementSelectorOptions CreateElementSelectorOptions(string targetIdDescription, CliElementSelectorWithoutTextDefaults defaults)
	{
		return new CliElementSelectorOptions(
			CreateOption<string?>("--target-id", targetIdDescription, defaults.TargetId),
			CreateOption<string?>("--type", "Match exact WPF type name.", defaults.Type),
			CreateOption<string?>("--type-contains", "Match WPF type name substring.", defaults.TypeContains),
			CreateOption<string?>("--name", "Match Name or AutomationProperties.Name.", defaults.Name),
			CreateOption<string?>("--automation-id", "Match AutomationProperties.AutomationId.", defaults.AutomationId),
			CreateOption<string?>("--text", "Match Text or Content.", null),
			CreateOption<string?>("--prop", "Semicolon-separated exact property filters, e.g. Name=Save;IsEnabled=true.", defaults.PropertyEquals),
			CreateOption<string?>("--contains", "Semicolon-separated property contains filters, e.g. Text=Save.", defaults.PropertyContains),
			CreateOption<string?>("--regex", "Semicolon-separated property regex filters, e.g. Name=^Save.", defaults.PropertyRegex),
			CreateBoolOption("--case-sensitive", "Use case-sensitive string matching.", defaults.CaseSensitive),
			CreateBoolOption("--first", "Use the first matching element.", defaults.First),
			CreateOption<int?>("--index", "Use a zero-based match index.", defaults.Index),
			CreateBoolOption("--require-visible", "Require IsVisible=true.", defaults.RequireVisible),
			CreateBoolOption("--require-enabled", "Require IsEnabled=true.", defaults.RequireEnabled));
	}

	private static Option<T> CreateOption<T>(string name, string description)
	{
		return new Option<T>(name, Array.Empty<string>())
		{
			Description = description,
			Recursive = true,
		};
	}

	private static Option<T> CreateOption<T>(string name, string description, T defaultValue)
	{
		var option = CreateOption<T>(name, description);
		option.DefaultValueFactory = _ => defaultValue;
		return option;
	}

	private static Option<bool> CreateBoolOption(string name, string description, bool defaultValue)
	{
		var option = CreateOption<bool>(name, description);
		option.Arity = ArgumentArity.ZeroOrOne;
		option.DefaultValueFactory = _ => defaultValue;
		option.CustomParser = result =>
		{
			if (result.Tokens.Count == 0)
				return true;

			if (bool.TryParse(result.Tokens[0].Value, out var value))
				return value;

			result.AddError($"Option `{name}` expects `true` or `false`.");
			return defaultValue;
		};
		return option;
	}

	private static string JoinCsv(System.Collections.Generic.IEnumerable<string> values)
	{
		return string.Join(",", values);
	}

	private static void AddCommonOptions(Command root, CliCommonOptions commonOptions)
	{
		root.Add(commonOptions.ProcessId);
		root.Add(commonOptions.ProcessName);
		root.Add(commonOptions.WindowTitle);
		root.Add(commonOptions.TimeoutMs);
		root.Add(commonOptions.Format);
		root.Add(commonOptions.Pretty);
		root.Add(commonOptions.HideEmpty);
		root.Add(commonOptions.UseShortIds);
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
	CliConfigOptions ConfigOptions,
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
	Option<bool> HideEmpty,
	Option<bool> UseShortIds,
	Option<bool> Debug,
	Option<bool> NoInject,
	Option<string?> PipeId,
	Option<bool> AllowActions,
	Option<bool> AllowArbitraryInvoke,
	Option<string> After);

public sealed record CliConfigOptions(
	Argument<string?> GetPath,
	Argument<string> SetPath,
	Argument<string> SetValue,
	Option<bool> SetJson,
	Argument<string> ClearPath,
	Option<bool> ResetYes);

public sealed record CliProcessesOptions(Option<string?> Name, Option<bool> ShowAll);

public sealed record CliTreeOptions(
	Option<string> Shape,
	Option<string?> Root,
	Option<int> MaxDepth,
	Option<int> Limit,
	Option<string> Properties,
	Option<string?> TypeNames,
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
