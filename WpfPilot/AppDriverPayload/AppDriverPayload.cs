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
	private static readonly IReadOnlyDictionary<string, IImmediateCommandHandler> ImmediateCommandHandlers = new Dictionary<string, IImmediateCommandHandler>
	{
		[ProtocolConstants.Commands.Hello] = Immediate<HelloCommandRequest>((request, command, reusableSession) => HelloCommand.Process(request, command, reusableSession?.PipeName ?? string.Empty, reusableSession is not null)),
		[ProtocolConstants.Commands.PipeStatus] = Immediate<PipeStatusCommandRequest>((request, command, reusableSession) => PipeStatusCommand.Process(request, command, reusableSession?.PipeName ?? string.Empty, reusableSession)),
		[ProtocolConstants.Commands.StartSending] = Immediate<StartSendingCommandRequest>(StartSendingCommand.Process),
		[ProtocolConstants.Commands.StopSending] = Immediate<StopSendingCommandRequest>(StopSendingCommand.Process),
	};

	private static readonly IReadOnlyDictionary<string, ICommandHandler> CommandHandlers = new Dictionary<string, ICommandHandler>
	{
		[ProtocolConstants.Commands.Ping] = Handler<PingCommandRequest>((request, command, treeService, _) => PingCommand.Process(request, command, treeService)),
		[ProtocolConstants.Commands.Invoke] = Handler<InvokeCommandRequest>((request, command, treeService, _) => InvokeCommand.ProcessAsync(request, command, RequireRoot(treeService))),
		[ProtocolConstants.Commands.RaiseEvent] = Handler<RaiseEventCommandRequest>((request, command, treeService, _) => RaiseEventCommand.Process(request, command, RequireRoot(treeService))),
		[ProtocolConstants.Commands.GetVisualTree] = Handler<GetVisualTreeCommandRequest>((request, command, treeService, _) => GetVisualTreeCommand.Process(request, command, treeService)),
		[ProtocolConstants.Commands.FindElement] = Handler<FindElementCommandRequest>((request, command, treeService, _) => FindElementCommand.Process(request, command, treeService)),
		[ProtocolConstants.Commands.SetProperty] = Handler<SetPropertyCommandRequest>((request, command, treeService, _) => SetPropertyCommand.Process(request, command, RequireRoot(treeService))),
		[ProtocolConstants.Commands.Click] = Handler<ClickCommandRequest>((request, command, treeService, _) => ClickCommand.Process(request, command, RequireRoot(treeService))),
		[ProtocolConstants.Commands.Focus] = Handler<FocusCommandRequest>((request, command, treeService, _) => FocusCommand.Process(request, command, RequireRoot(treeService))),
		[ProtocolConstants.Commands.TypeText] = Handler<TypeTextCommandRequest>((request, command, treeService, _) => TypeTextCommand.Process(request, command, RequireRoot(treeService))),
		[ProtocolConstants.Commands.KeyPress] = Handler<KeyPressCommandRequest>((request, command, _, _) => KeyPressCommand.Process(request, command)),
		[ProtocolConstants.Commands.KnownOperation] = Handler<KnownOperationCommandRequest>((request, command, treeService, _) => KnownOperationCommand.Process(request, command, RequireRoot(treeService))),
		[ProtocolConstants.Commands.KnownRoutedEvent] = Handler<KnownRoutedEventCommandRequest>((request, command, treeService, _) => KnownRoutedEventCommand.Process(request, command, RequireRoot(treeService))),
		[ProtocolConstants.Commands.Screenshot] = Handler<ScreenshotCommandRequest>((request, command, treeService, _) => ScreenshotCommand.Process(request, command, RequireRoot(treeService))),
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
			Exit("Injected into a process without a supported WPF or WinForms UI root. This could happen if the app has a boot up screen phase, or the like.");

		try
		{
			AppDomain.CurrentDomain.AssemblyResolve += (object? sender, ResolveEventArgs args) =>
				AssemblyResolver(sender, args, dllPath);

			RunOnUIThread(_ =>
			{
				if (Application.Current is not null)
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
			thread.SetApartmentState(ApartmentState.STA);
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
				Command command;
				try
				{
					command = channel.WaitForNextCommand();
				}
				catch (Exception ex) when (ex is EndOfStreamException or IOException or ObjectDisposedException)
				{
					Log.Info($"Command pipe `{pipeName}` disconnected.\n{ex}");
					channel.Dispose();
					return;
				}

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

		if (TryProcessNativeCommand(commandKind, command, reusableSession, allowUntargetedCommands: false))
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
			var propNames = ReadPropNamesForCommand(commandKind, command);

			var treeService = new TreeService(propNames ?? new HashSet<string>());
			treeService.Construct(rootObject, null, omitChildren: false);

			if (treeService.ContainsWpfTargets || treeService.ContainsWinFormsTargets)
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

		if (result == UIThreadRunResult.Pending && !command.CheckHasResponded() &&
			TryProcessNativeCommand(commandKind, command, reusableSession, allowUntargetedCommands: true))
		{
			result = UIThreadRunResult.Finished;
		}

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

	private static bool TryProcessNativeCommand(
		string commandKind,
		Command command,
		ReusablePipeSession? reusableSession,
		bool allowUntargetedCommands)
	{
		if (!ShouldProcessNatively(commandKind, command, allowUntargetedCommands))
			return false;

		var treeService = NativeWindowService.TryCreateTreeService(ReadPropNamesForCommand(commandKind, command));
		if (treeService is null)
			return false;

		using (treeService)
		{
			try
			{
				ProcessCommand(command, treeService, reusableSession).ConfigureAwait(false).GetAwaiter().GetResult();
			}
			catch (Exception e)
			{
				command.Respond(StandardIpcResponse.FromError(e.ToString()));
			}
		}

		return command.CheckHasResponded();
	}

	private static bool ShouldProcessNatively(string commandKind, Command command, bool allowUntargetedCommands)
	{
		var targetId = CommandValueReader.GetOptionalString(command.Value, ProtocolConstants.Properties.TargetId);
		if (NativeWindow.IsNativeTargetId(targetId) || NativeAutomationElement.IsAutomationTargetId(targetId))
		{
			return commandKind is ProtocolConstants.Commands.Click
				or ProtocolConstants.Commands.Focus
				or ProtocolConstants.Commands.TypeText
				or ProtocolConstants.Commands.SetProperty
				or ProtocolConstants.Commands.KnownOperation
				or ProtocolConstants.Commands.Screenshot;
		}

		if (!allowUntargetedCommands)
			return false;

		return commandKind is ProtocolConstants.Commands.GetVisualTree
			or ProtocolConstants.Commands.FindElement
			or ProtocolConstants.Commands.Screenshot
			or ProtocolConstants.Commands.KeyPress;
	}

	private static HashSet<string> ReadPropNamesForCommand(string commandKind, Command command)
	{
		return commandKind == ProtocolConstants.Commands.GetVisualTree || commandKind == ProtocolConstants.Commands.FindElement ?
			new HashSet<string>(CommandValueReader.GetStringValues(command.Value, ProtocolConstants.Properties.PropNames)) :
			new HashSet<string>();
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
		var request = DeserializeRequest(handler.RequestType, command);
		await handler.ExecuteAsync(request, command, treeService, reusableSession).ConfigureAwait(false);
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
		var request = DeserializeRequest(handler.RequestType, command);
		handler.Execute(request, command, reusableSession);
		return true;
	}

	private static object DeserializeRequest(Type requestType, Command command)
	{
		return CommandValueReader.Read(requestType, command.Value);
	}

	private static ICommandHandler Handler<TRequest>(Action<TRequest, Command, TreeService, ReusablePipeSession?> execute)
	{
		return Handler<TRequest>((request, command, treeService, reusableSession) =>
		{
			execute(request, command, treeService, reusableSession);
			return Task.CompletedTask;
		});
	}

	private static ICommandHandler Handler<TRequest>(Func<TRequest, Command, TreeService, ReusablePipeSession?, Task> execute)
	{
		return new CommandHandler<TRequest>(execute);
	}

	private static IImmediateCommandHandler Immediate<TRequest>(Action<TRequest, Command, ReusablePipeSession?> execute)
	{
		return new ImmediateCommandHandler<TRequest>(execute);
	}

	private static TreeItem RequireRoot(TreeService treeService)
	{
		return treeService.RootTreeItem ?? throw new InvalidOperationException("Unexpected TreeService state: missing root tree item.");
	}

	private interface ICommandHandler
	{
		Type RequestType { get; }

		Task ExecuteAsync(object request, Command command, TreeService treeService, ReusablePipeSession? reusableSession);
	}

	private interface ICommandHandler<in TRequest> : ICommandHandler
	{
		Task ExecuteAsync(TRequest request, Command command, TreeService treeService, ReusablePipeSession? reusableSession);
	}

	private sealed class CommandHandler<TRequest> : ICommandHandler<TRequest>
	{
		private readonly Func<TRequest, Command, TreeService, ReusablePipeSession?, Task> Execute;

		public CommandHandler(Func<TRequest, Command, TreeService, ReusablePipeSession?, Task> execute)
		{
			Execute = execute ?? throw new ArgumentNullException(nameof(execute));
		}

		public Type RequestType => typeof(TRequest);

		public Task ExecuteAsync(TRequest request, Command command, TreeService treeService, ReusablePipeSession? reusableSession)
		{
			return Execute(request, command, treeService, reusableSession);
		}

		public Task ExecuteAsync(object request, Command command, TreeService treeService, ReusablePipeSession? reusableSession)
		{
			return ExecuteAsync((TRequest) request, command, treeService, reusableSession);
		}
	}

	private interface IImmediateCommandHandler
	{
		Type RequestType { get; }

		void Execute(object request, Command command, ReusablePipeSession? reusableSession);
	}

	private interface IImmediateCommandHandler<in TRequest> : IImmediateCommandHandler
	{
		void Execute(TRequest request, Command command, ReusablePipeSession? reusableSession);
	}

	private sealed class ImmediateCommandHandler<TRequest> : IImmediateCommandHandler<TRequest>
	{
		private readonly Action<TRequest, Command, ReusablePipeSession?> ExecuteAction;

		public ImmediateCommandHandler(Action<TRequest, Command, ReusablePipeSession?> execute)
		{
			ExecuteAction = execute ?? throw new ArgumentNullException(nameof(execute));
		}

		public Type RequestType => typeof(TRequest);

		public void Execute(TRequest request, Command command, ReusablePipeSession? reusableSession)
		{
			ExecuteAction(request, command, reusableSession);
		}

		public void Execute(object request, Command command, ReusablePipeSession? reusableSession)
		{
			Execute((TRequest) request, command, reusableSession);
		}
	}

	internal static async Task<UIThreadRunResult> CheckIfShowDialogCalledOrTimeout(int timeoutMs, CancellationToken token)
	{
		var startTime = DateTime.UtcNow;
		var nativeDialogGraceMs = Math.Min(timeoutMs, 250);
		while (!AppHooks.ShowDialogCalled && (DateTime.UtcNow - startTime).TotalMilliseconds < timeoutMs)
		{
			if (token.IsCancellationRequested)
				return UIThreadRunResult.Finished;

			if ((DateTime.UtcNow - startTime).TotalMilliseconds >= nativeDialogGraceMs &&
				NativeWindowService.HasRootWindowsForCurrentProcess())
			{
				return UIThreadRunResult.Pending;
			}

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
