namespace WpfPilot.AppDriverPayload;

using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using WpfPilot.AppDriverPayload.Commands;
using WpfPilot.Contracts;
using WpfPilot.Interop;
using WpfPilot.Utility;
using WpfPilot.Utility.WpfUtility.Tree;
using static WpfPilot.Utility.ThreadUtility;
using Command = WpfPilot.Interop.NamedPipeServer.Command;

public static class AppDriverPayload
{
	private delegate void ImmediateCommandHandler(Command command, ReusablePipeSession? reusableSession);
	private delegate Task PayloadCommandHandler(Command command, TreeService treeService, ReusablePipeSession? reusableSession);

	private static readonly IReadOnlyDictionary<string, ImmediateCommandHandler> ImmediateCommandHandlers = new Dictionary<string, ImmediateCommandHandler>
	{
		[ProtocolConstants.Commands.Hello] = (command, reusableSession) => HelloCommand.Process(command, reusableSession?.PipeName ?? string.Empty, reusableSession is not null),
		[ProtocolConstants.Commands.PipeStatus] = (command, reusableSession) => PipeStatusCommand.Process(command, reusableSession?.PipeName ?? string.Empty, reusableSession),
		[ProtocolConstants.Commands.StartSending] = (command, reusableSession) => StartSendingCommand.Process(command, reusableSession),
		[ProtocolConstants.Commands.StopSending] = (command, reusableSession) => StopSendingCommand.Process(command, reusableSession),
	};

	private static readonly IReadOnlyDictionary<string, PayloadCommandHandler> CommandHandlers = new Dictionary<string, PayloadCommandHandler>
	{
		[ProtocolConstants.Commands.Ping] = Complete((command, treeService, _) => PingCommand.Process(command, treeService)),
		[ProtocolConstants.Commands.Invoke] = (command, treeService, _) => InvokeCommand.ProcessAsync(command, RequireRoot(treeService)),
		[ProtocolConstants.Commands.RaiseEvent] = Complete((command, treeService, _) => RaiseEventCommand.Process(command, RequireRoot(treeService))),
		[ProtocolConstants.Commands.GetVisualTree] = Complete((command, treeService, _) => GetVisualTreeCommand.Process(command, treeService)),
		[ProtocolConstants.Commands.FindElement] = Complete((command, treeService, _) => FindElementCommand.Process(command, treeService)),
		[ProtocolConstants.Commands.SetProperty] = Complete((command, treeService, _) => SetPropertyCommand.Process(command, RequireRoot(treeService))),
		[ProtocolConstants.Commands.Click] = Complete((command, treeService, _) => ClickCommand.Process(command, RequireRoot(treeService))),
		[ProtocolConstants.Commands.Focus] = Complete((command, treeService, _) => FocusCommand.Process(command, RequireRoot(treeService))),
		[ProtocolConstants.Commands.TypeText] = Complete((command, treeService, _) => TypeTextCommand.Process(command, RequireRoot(treeService))),
		[ProtocolConstants.Commands.KeyPress] = Complete((command, _, _) => KeyPressCommand.Process(command)),
		[ProtocolConstants.Commands.KnownOperation] = Complete((command, treeService, _) => KnownOperationCommand.Process(command, RequireRoot(treeService))),
		[ProtocolConstants.Commands.KnownRoutedEvent] = Complete((command, treeService, _) => KnownRoutedEventCommand.Process(command, RequireRoot(treeService))),
		[ProtocolConstants.Commands.Screenshot] = Complete((command, treeService, _) => ScreenshotCommand.Process(command, RequireRoot(treeService))),
	};

	public static int StartAppDriver(string args)
	{
		Log.Info($"Loading {nameof(AppDriverPayload)} into target process.");

		// Eg `pid-123-{guid}?C:\code\WpfApp\TestSuite\` or `pid-123?C:\code\WpfApp\TestSuite\?mode=ReusableCli`
		var startupOptions = AppDriverPayloadStartupOptions.Parse(args);
		var pipeName = startupOptions.PipeName;
		var dllPath = startupOptions.DllPath;

		var testRun = RunOnUIThread(_ => { });
		if (testRun == UIThreadRunResult.Unable)
			Exit("Injected into a non-UI thread. This could happen if the app has a boot up screen phase, or the like.");

		try
		{
			AppDomain.CurrentDomain.AssemblyResolve += (object? sender, ResolveEventArgs args) =>
				AssemblyResolver(sender, args, dllPath);

			RunOnUIThread(_ =>
			{
				Application.Current.DispatcherUnhandledException += ExceptionLog.DispatchHandler($"{pipeName}-crash.txt");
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
		// Pipe listeners are synchronous worker loops; only this worker thread blocks, never the WPF dispatcher.
		return ProcessCommandWithUiAsync(command, reusableSession).ConfigureAwait(false).GetAwaiter().GetResult();
	}

	internal static async Task<UIThreadRunResult> ProcessCommandWithUiAsync(Command command, ReusablePipeSession? reusableSession = null)
	{
		var commandKind = GetCommandKind(command);
		if (TryProcessImmediateCommand(commandKind, command, reusableSession))
			return UIThreadRunResult.Finished;

		var cts = new CancellationTokenSource();

		// Calculate appropriate timeout for the command.
		var timeoutMs = CommandValueReader.GetInt32(command.Value, ProtocolConstants.Properties.TimeoutMs) ?? 1_000;
		if (commandKind == ProtocolConstants.Commands.GetVisualTree || commandKind == ProtocolConstants.Commands.Screenshot)
		{
			timeoutMs = 5_000;
		}

		// Check if a dialog was opened with `ShowDialog` or a command timeout occurred and early return if so.
		Task<UIThreadRunResult> showDialogCheckerTask = RunOnStaThread(() => CheckIfShowDialogCalledOrTimeout(timeoutMs, cts.Token));

		Task<UIThreadRunResult> ranOnUIThreadTask = RunOnUIThreadAsync(async rootObject =>
		{
			var propNames = commandKind == ProtocolConstants.Commands.GetVisualTree || commandKind == ProtocolConstants.Commands.FindElement ?
				new HashSet<string>(CommandValueReader.GetStringValues(command.Value, ProtocolConstants.Properties.PropNames)) :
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
				command.Respond(StandardIpcResponse.FromError(e.ToString()));
			}
		});

		var firstCompleted = await Task.WhenAny(ranOnUIThreadTask, showDialogCheckerTask).ConfigureAwait(false);
		var result = await firstCompleted.ConfigureAwait(false);

		// Ensure task is cleaned up before continuing.
		cts.Cancel();
		await showDialogCheckerTask.ConfigureAwait(false);
		AppHooks.ShowDialogCalled = false;

		if (result == UIThreadRunResult.Pending && !command.CheckHasResponded())
		{
			command.Respond(StandardIpcResponse.PendingResult());
		}

		// The command is only complete once it has written a protocol response. This also protects against handlers that
		// complete without responding.
		while (!command.CheckHasResponded() && result != UIThreadRunResult.Unable)
			await Task.Delay(10).ConfigureAwait(false);

		return result;
	}

	internal static async Task ProcessCommand(Command command, TreeService treeService, ReusablePipeSession? reusableSession = null)
	{
		var commandKind = GetCommandKind(command);
		if (TryProcessImmediateCommand(commandKind, command, reusableSession))
			return;

		if (!CommandHandlers.TryGetValue(commandKind, out var handler))
		{
			Log.Info($"Unsupported command kind received: {commandKind}");
			command.Respond(StandardIpcResponse.FromError($"Unsupported command kind: {commandKind}"));
			return;
		}

		Log.Info($"Processing {commandKind}", command.Value);
		await handler(command, treeService, reusableSession).ConfigureAwait(false);
	}

	internal static string GetCommandKind(Command command)
	{
		return CommandValueReader.GetOptionalString(command.Value, ProtocolConstants.Properties.Kind) ?? string.Empty;
	}

	private static bool TryProcessImmediateCommand(string commandKind, Command command, ReusablePipeSession? reusableSession)
	{
		if (!ImmediateCommandHandlers.TryGetValue(commandKind, out var handler))
			return false;

		Log.Info($"Processing {commandKind}", command.Value);
		handler(command, reusableSession);
		return true;
	}

	private static PayloadCommandHandler Complete(Action<Command, TreeService, ReusablePipeSession?> handler)
	{
		return (command, treeService, reusableSession) =>
		{
			handler(command, treeService, reusableSession);
			return Task.CompletedTask;
		};
	}

	private static TreeItem RequireRoot(TreeService treeService)
	{
		return treeService.RootTreeItem ?? throw new InvalidOperationException("Unexpected TreeService state: missing root tree item.");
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

		Assembly? TryLoad(string dll)
		{
			var assemblyPath = Path.Combine(dllPath, dll);
			return File.Exists(assemblyPath) ? Assembly.LoadFile(assemblyPath) : null;
		}

		if (args.Name?.StartsWith("Newtonsoft.Json,") == true)
			return Load("Newtonsoft.Json.dll");

		if (args.Name?.StartsWith("Serialize.Linq,") == true)
			return Load("Serialize.Linq.dll");

		if (args.Name?.StartsWith("System.ValueTuple,") == true)
			return Load("System.ValueTuple.dll");

		if (!string.IsNullOrWhiteSpace(args.Name))
		{
			var requestedAssemblyName = new AssemblyName(args.Name).Name;
			if (!string.IsNullOrWhiteSpace(requestedAssemblyName))
			{
				var assembly = TryLoad($"{requestedAssemblyName}.dll");
				if (assembly != null)
					return assembly;
			}
		}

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
		Load("Serialize.Linq.dll");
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
