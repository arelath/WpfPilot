namespace WpfPilot.AppDriverPayload;

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using WpfPilot.AppDriverPayload.Commands;
using WpfPilot.Interop;
using WpfPilot.Utility;
using WpfPilot.Utility.WpfUtility;
using WpfPilot.Utility.WpfUtility.Tree;
using static WpfPilot.Utility.ThreadUtility;
using Command = WpfPilot.Interop.NamedPipeServer.Command;

public static class AppDriverPayload
{
	public static int StartAppDriver(string args)
	{
		Log.Info($"Loading {nameof(AppDriverPayload)} into target process.");

		// Eg `pid-123-{guid}?C:\code\WpfApp\TestSuite\` or `pid-123?C:\code\WpfApp\TestSuite\?mode=ReusableCli`
		var startupOptions = AppDriverPayloadStartupOptions.Parse(args);
		var pipeName = startupOptions.PipeName;
		var dllPath = startupOptions.DllPath;

		var testRun = RunOnUIThread(rootObject => Task.FromResult(true));
		if (testRun == UIThreadRunResult.Unable)
			Exit("Injected into a non-UI thread. This could happen if the app has a boot up screen phase, or the like.");

		try
		{
			AppDomain.CurrentDomain.AssemblyResolve += (object? sender, ResolveEventArgs args) =>
				AssemblyResolver(sender, args, dllPath);

			RunOnUIThread(_ =>
			{
				Application.Current.DispatcherUnhandledException += ExceptionLog.DispatchHandler($"{pipeName}-crash.txt");
				return Task.FromResult(true);
			});
			AppDomain.CurrentDomain.UnhandledException += ExceptionLog.Handler($"{pipeName}-crash.txt");
		}
		catch (Exception e)
		{
			Exit($"Failed to hook AssemblyResolve in {nameof(StartAppDriver)}\n{e}");
		}

		LoadDependencies(dllPath);

		if (startupOptions.IsReusableCliMode)
		{
			ReusablePipeSessionRegistry.GetOrStart(pipeName);
		}
		else
		{
			var thread = new Thread(() => CommandLoop(pipeName))
			{
				IsBackground = true
			};
			thread.Start();
		}

		Log.Info($"Successfully injected {nameof(AppDriverPayload)} into App");
		return 0;
	}

	private static void CommandLoop(string pipeName)
	{
		Log.Info($"Processing Commands in {nameof(CommandLoop)} using pipe `{pipeName}`");

		var channel = new NamedPipeServer(pipeName);

		// Due to re-entry, we need to lock the loop to ensure we don't process multiple commands at once.
		var loopLock = new object();

		while (true)
		{
			lock (loopLock)
			{
				var command = channel.WaitForNextCommand();
				if (ProcessCommandWithUi(command) == UIThreadRunResult.Unable)
				{
					channel.Dispose();
					return;
				}
			}
		}
	}

	internal static UIThreadRunResult ProcessCommandWithUi(Command command, ReusablePipeSession? reusableSession = null)
	{
		var commandKind = GetCommandKind(command);
		if (commandKind == nameof(HelloCommand))
		{
			HelloCommand.Process(command, reusableSession?.PipeName ?? string.Empty, reusableSession is not null);
			return UIThreadRunResult.Finished;
		}

		if (commandKind == nameof(PipeStatusCommand))
		{
			PipeStatusCommand.Process(command, reusableSession?.PipeName ?? string.Empty, reusableSession);
			return UIThreadRunResult.Finished;
		}

		if (commandKind == nameof(StartSendingCommand))
		{
			StartSendingCommand.Process(command, reusableSession);
			return UIThreadRunResult.Finished;
		}

		if (commandKind == nameof(StopSendingCommand))
		{
			StopSendingCommand.Process(command, reusableSession);
			return UIThreadRunResult.Finished;
		}

		var cts = new CancellationTokenSource();

		// Calculate appropriate timeout for the command.
		var timeoutMs = GetCommandIntValue(command.Value, "TimeoutMs") ?? 1_000;
		if (commandKind == nameof(GetVisualTreeCommand) || commandKind == nameof(ScreenshotCommand))
		{
			timeoutMs = 5_000;
		}

		// Check if a dialog was opened with `ShowDialog` or a command timeout occurred and early return if so.
		Task<UIThreadRunResult> showDialogCheckerTask = RunOnStaThread(async () => await CheckIfShowDialogCalledOrTimeout(timeoutMs, cts.Token));

		Task<UIThreadRunResult> ranOnUIThreadTask = Task.Run(() => RunOnUIThread(async rootObject =>
		{
			var propNames = commandKind == nameof(GetVisualTreeCommand) ?
				GetCommandStringSetValue(command.Value, "PropNames") :
				new HashSet<string>();

			var treeService = new TreeService(propNames ?? new HashSet<string>());
			treeService.Construct(rootObject, null, omitChildren: false);

			AppHooks.EnsureHooked();

			try
			{
				await ProcessCommand(command, treeService, reusableSession);
			}
			catch (Exception e)
			{
				command.Respond(new { Error = e.ToString() });
			}
		}));

		var firstCompleted = Task.WhenAny(ranOnUIThreadTask, showDialogCheckerTask).GetAwaiter().GetResult();
		var result = firstCompleted.GetAwaiter().GetResult();

		// Ensure task is cleaned up before continuing.
		cts.Cancel();
		showDialogCheckerTask?.GetAwaiter().GetResult();
		AppHooks.ShowDialogCalled = false;

		if (result == UIThreadRunResult.Pending && !command.CheckHasResponded())
		{
			command.Respond(new { Value = "PendingResult" });
		}

		// Even though ranOnUIThread has returned, there may still be async work to do, since it will return when the first await is hit, NOT when the async work is done.
		// We are only finished when `command.CheckHasResponded()` is true.
		while (!command.CheckHasResponded() && result != UIThreadRunResult.Unable)
			Task.Delay(10).GetAwaiter().GetResult();

		return result;
	}

	internal static async Task ProcessCommand(Command command, TreeService treeService, ReusablePipeSession? reusableSession = null)
	{
		var commandKind = GetCommandKind(command);
		switch (commandKind)
		{
			case nameof(PingCommand):
				Log.Info("Processing Ping command", command.Value);
				PingCommand.Process(command, treeService);
				break;
			case nameof(InvokeCommand):
				Log.Info("Processing Invoke command", command.Value);
				await InvokeCommand.ProcessAsync(command, treeService.RootTreeItem);
				break;
			case nameof(RaiseEventCommand):
				Log.Info("Processing RaiseEvent command", command.Value);
				RaiseEventCommand.Process(command, treeService.RootTreeItem);
				break;
			case nameof(GetVisualTreeCommand):
				Log.Info("Processing GetVisualTree command");
				GetVisualTreeCommand.Process(command, treeService);
				break;
			case nameof(SetPropertyCommand):
				Log.Info("Processing SetProperty command", command.Value);
				SetPropertyCommand.Process(command, treeService.RootTreeItem);
				break;
			case nameof(ClickCommand):
				Log.Info("Processing Click command", command.Value);
				ClickCommand.Process(command, treeService.RootTreeItem);
				break;
			case nameof(FocusCommand):
				Log.Info("Processing Focus command", command.Value);
				FocusCommand.Process(command, treeService.RootTreeItem);
				break;
			case nameof(TypeTextCommand):
				Log.Info("Processing TypeText command", command.Value);
				TypeTextCommand.Process(command, treeService.RootTreeItem);
				break;
			case nameof(KeyPressCommand):
				Log.Info("Processing KeyPress command", command.Value);
				KeyPressCommand.Process(command);
				break;
			case nameof(KnownOperationCommand):
				Log.Info("Processing KnownOperation command", command.Value);
				KnownOperationCommand.Process(command, treeService.RootTreeItem);
				break;
			case nameof(KnownRoutedEventCommand):
				Log.Info("Processing KnownRoutedEvent command", command.Value);
				KnownRoutedEventCommand.Process(command, treeService.RootTreeItem);
				break;
			case nameof(ScreenshotCommand):
				Log.Info("Processing Screenshot command", command.Value);
				ScreenshotCommand.Process(command, treeService.RootTreeItem);
				break;
			case nameof(HelloCommand):
				Log.Info("Processing Hello command", command.Value);
				HelloCommand.Process(command, reusableSession?.PipeName ?? string.Empty, reusableSession is not null);
				break;
			case nameof(PipeStatusCommand):
				Log.Info("Processing PipeStatus command", command.Value);
				PipeStatusCommand.Process(command, reusableSession?.PipeName ?? string.Empty, reusableSession);
				break;
			case nameof(StartSendingCommand):
				Log.Info("Processing StartSending command", command.Value);
				StartSendingCommand.Process(command, reusableSession);
				break;
			case nameof(StopSendingCommand):
				Log.Info("Processing StopSending command", command.Value);
				StopSendingCommand.Process(command, reusableSession);
				break;
			default:
				Log.Info($"Unsupported command kind received: {commandKind}");
				command.Respond(new { Error = $"Unsupported command kind: {commandKind}" });
				break;
		}
	}

	internal static string GetCommandKind(Command command)
	{
		if (command.Value is IDictionary<string, object> dictionary &&
			dictionary.TryGetValue("Kind", out var dictionaryKind) &&
			dictionaryKind is not null)
		{
			return dictionaryKind.ToString() ?? string.Empty;
		}

		return PropInfo.GetPropertyValue(command.Value, "Kind")?.ToString() ?? string.Empty;
	}

	private static object? GetCommandValue(object commandValue, string name)
	{
		if (commandValue is IDictionary<string, object> dictionary &&
			dictionary.TryGetValue(name, out var dictionaryValue))
		{
			return dictionaryValue;
		}

		return PropInfo.GetPropertyValue(commandValue, name);
	}

	private static int? GetCommandIntValue(object commandValue, string name)
	{
		var value = GetCommandValue(commandValue, name);
		if (value is null)
			return null;

		try
		{
			return Convert.ToInt32(value);
		}
		catch
		{
			return null;
		}
	}

	private static HashSet<string> GetCommandStringSetValue(object commandValue, string name)
	{
		var value = GetCommandValue(commandValue, name);
		if (value is null)
			return new HashSet<string>();

		if (value is string stringValue)
			return new HashSet<string> { stringValue };

		if (value is IEnumerable enumerable)
		{
			var result = new HashSet<string>();
			foreach (var item in enumerable)
			{
				if (item is not null)
					result.Add(item.ToString()!);
			}

			return result;
		}

		return new HashSet<string> { value.ToString()! };
	}

	internal static async Task<UIThreadRunResult> CheckIfShowDialogCalledOrTimeout(int timeoutMs, CancellationToken token)
	{
		var startTime = DateTime.UtcNow;
		while (!AppHooks.ShowDialogCalled && (DateTime.UtcNow - startTime).TotalMilliseconds < timeoutMs)
		{
			if (token.IsCancellationRequested)
				return UIThreadRunResult.Finished;

			try
			{
				await Task.Delay(50, token);
			}
			catch (TaskCanceledException)
			{
				return UIThreadRunResult.Finished;
			}
		}

		return UIThreadRunResult.Pending;
	}

	private static Assembly? AssemblyResolver(object? sender, ResolveEventArgs args, string dllPath)
	{
		// Maintainers note: do not add any references to `Newtonsoft.Json` (for example, to log a message) in this block or it could trigger an infinite recursion exception.
		// This is because Newtonsoft.Json itself may have not yet been loaded, so referencing it will trigger this block of code again and again.

		if (args.Name?.StartsWith("WpfPilot,") == true)
			return Assembly.GetExecutingAssembly();

		/**
		 * For a primer on DLL resolving see:
		 * https://learn.microsoft.com/en-us/dotnet/core/dependency-loading/default-probing (Core)
		 * https://github.com/dotnet/cli/blob/rel/1.0.0/Documentation/specs/runtime-configuration-file.md (Core)
		 * https://learn.microsoft.com/en-us/dotnet/framework/deployment/how-the-runtime-locates-assemblies (Framework)
		 * There are some differences between .NET Core and .NET Framework, but the general ideas are the same.
		 * `Assembly.LoadFile` is used instead of `Assembly.(Unsafe)LoadFrom` because the latter throws `FileLoadException` for a small percentage of assemblies, particularly `System.*` assemblies.
		 */
		Assembly Load(string dll) => Assembly.LoadFile(Path.Combine(dllPath, dll));

		if (args.Name?.StartsWith("Newtonsoft.Json,") == true)
			return Load("Newtonsoft.Json.dll");

		if (args.Name?.StartsWith("System.ValueTuple,") == true)
			return Load("System.ValueTuple.dll");

		return null;
	}

	private static void LoadDependencies(string dllPath)
	{
		/**
		 * Some DLLs must be loaded via the `AssemblyResolver` method, others must be loaded following the below pattern.
		 * It is not known why some DLLs require `AssemblyResolver` and others require `Assembly.UnsafeLoadFrom`.
		 * Some may even require a combination of both.
		 *
		 * GUIDELINES WHEN ADDING A NEW DEPENDENCY
		 * - Choose the minimal version of the dependency that works. For example `System.Drawing.Common` 4.7.2 is used instead of 7.0.0.
		 * This is because the injected app may be using a lower version of the dependency, if version 7.0.0 is used when the app is on 6.0.0, then an exception will be thrown.
		 * However if version 4.7.2 is used when the app is on 6.0.0, no exception will be thrown and 6.0.0 will be used.
		 * Patch version differences seem to load fine. For example if the app is on `Newtonsoft.Json` 13.0.1 and we're on 13.0.2, there is no exception thrown.
		 * - Handle and report version mismatches to the user gracefully.
		 * - Avoid dependencies in general.
		 */
		void Load(string dll) => TryUnsafeLoadFrom(Path.Combine(dllPath, dll));
		Load("0Harmony.dll");
		Load("Newtonsoft.Json.dll");
		Load("System.ValueTuple.dll"); // Only needed for .NET Framework.
	}

	private static void TryUnsafeLoadFrom(string assemblyPath)
	{
		try
		{
			Assembly.UnsafeLoadFrom(assemblyPath);
		}
		catch
		{
			// The assembly is unsupported on this platform or the injected app has its own conflicting version.
			// Sometimes the `dotnet` assemblies do not have the `netframework` assemblies, or vice versa.
		}
	}

	// HACK: For some reason we cannot exit as failure using `return 1;` and have to throw an exception instead.
	// Otherwise, the injector executable treats the exit code as success.
	private static void Exit(string message)
	{
		Log.Info(message);
		throw new InvalidOperationException(message);
	}
}
