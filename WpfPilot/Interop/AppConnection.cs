namespace WpfPilot.Interop;

using System;
using System.IO;
using System.Reflection;
using WpfPilot.Utility;

internal sealed class AppConnection : IDisposable
{
	private AppConnection(
		WpfProcess process,
		NamedPipeClient channel,
		string pipeName,
		string? dllRootDirectory,
		bool ownsProcess,
		bool reusesPipe)
	{
		Process = process;
		Channel = channel;
		PipeName = pipeName;
		DllRootDirectory = dllRootDirectory;
		OwnsProcess = ownsProcess;
		ReusesPipe = reusesPipe;
	}

	public static AppConnection CreateInjected(
		WpfProcess process,
		string pipeName,
		string? dllRootDirectory = null,
		bool ownsProcess = true,
		bool reusesPipe = false)
	{
		return CreateInjected(
			process,
			new AppDriverOptions
			{
				DllRootDirectory = dllRootDirectory,
				OwnsProcess = ownsProcess,
				PipeName = pipeName,
				ReusesPipe = reusesPipe,
			});
	}

	public static AppConnection CreateInjected(WpfProcess process, AppDriverOptions options)
	{
		_ = process ?? throw new ArgumentNullException(nameof(process));
		_ = options ?? throw new ArgumentNullException(nameof(options));

		Temp.CleanStaleFiles();
		if (options.OwnsProcess)
			ProcessCloseOnParentClose.Add(process.Process);

		var pipeName = options.PipeName ?? $"pid-{process.Id}-{Guid.NewGuid()}";
		var resolvedDllRootDirectory = options.DllRootDirectory ?? Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
		var injectionRetryCount = Math.Max(1, (int) Math.Ceiling(options.InjectionTimeoutMs / 1000d));
		Retry.With(() =>
		{
			process.Refresh();
			Injector.InjectAppDriver(process, pipeName, resolvedDllRootDirectory, options.PayloadStartupArguments);
		}, retryIntervalMs: 1000, retryCount: injectionRetryCount);

		var channel = new NamedPipeClient(
			pipeName,
			getProcessExitCode: () =>
			{
				process.Process.Refresh();
				return process.Process.HasExited ? process.Process.ExitCode : null;
			},
			reinject: () =>
			{
				process.Process.Refresh();
				Injector.InjectAppDriver(process, pipeName, resolvedDllRootDirectory, options.PayloadStartupArguments);
			});

		return new AppConnection(process, channel, pipeName, resolvedDllRootDirectory, options.OwnsProcess, options.ReusesPipe);
	}

	public void Dispose()
	{
		Channel.Dispose();
		if (OwnsProcess && !Process.Process.HasExited)
			Process.Process.Kill();
	}

	public WpfProcess Process { get; }
	public NamedPipeClient Channel { get; }
	public string PipeName { get; }
	public string? DllRootDirectory { get; }
	public bool OwnsProcess { get; }
	public bool ReusesPipe { get; }
}
