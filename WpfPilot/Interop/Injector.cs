namespace WpfPilot.Interop;

using System;
using System.Diagnostics;
using System.IO;
using WpfPilot.Utility;
using WpfPilot.Utility.WindowsAPI;

internal static class Injector
{
	public static void InjectAppDriver(WpfProcess process, string pipeName, string dllRootDirectory, string? payloadStartupArguments = null)
	{
		if (process.Process.HasExited)
		{
			var exitCode = GetExitCode(process.Process);
			if (exitCode != 0)
				ProcessUtility.ThrowOnAppErrorCode(exitCode, pipeName); // App crashed.
			else
				return; // Nothing to inject into.
		}

		var injectorExe = ResolveInjectorExe(process.Architecture, dllRootDirectory);

		var isElevated = NativeMethods.IsProcessElevated(process.Process);
		var processStartInfo = new ProcessStartInfo(injectorExe)
		{
			Arguments = BuildInjectorArguments(pipeName, dllRootDirectory, process.Id, payloadStartupArguments),
			UseShellExecute = false,
			CreateNoWindow = true,
			WindowStyle = ProcessWindowStyle.Hidden,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			Verb = isElevated ? "runas" : "",
		};

		using var injector = Process.Start(processStartInfo);
		var standardOutput = injector?.StandardOutput.ReadToEndAsync();
		var standardError = injector?.StandardError.ReadToEndAsync();
		injector?.WaitForExit();
		var output = standardOutput?.GetAwaiter().GetResult();
		var error = standardError?.GetAwaiter().GetResult();
		if (injector?.ExitCode != 0)
		{
			throw new InvalidOperationException(string.Join(Environment.NewLine, new[] { error, output }));
		}
	}

	internal static string BuildInjectorArguments(string pipeName, string dllRootDirectory, int processId, string? payloadStartupArguments = null)
	{
		var arguments = $"{pipeName}?{dllRootDirectory}?{processId}";
		if (!string.IsNullOrWhiteSpace(payloadStartupArguments))
			arguments += $"?{payloadStartupArguments}";

		return arguments;
	}

	internal static string ResolveInjectorExe(string architecture, string dllRootDirectory)
	{
		var architectureFolder = architecture switch
		{
			"x64" => "x64",
			"x86" => "x86",
			_ => throw new NotImplementedException($"Process with architecture `{architecture}` is unsupported."),
		};
		var contentFilePath = Path.Combine(dllRootDirectory, $@"contentFiles\any\any\WpfPilotResources\{architectureFolder}\WpfPilot.Injector.exe");
		if (File.Exists(contentFilePath))
			return contentFilePath;

		return Path.Combine(dllRootDirectory, $@"WpfPilotResources\{architectureFolder}\WpfPilot.Injector.exe");
	}

	private static int GetExitCode(Process process)
	{
		try
		{
			return process.ExitCode;
		}
		catch (InvalidOperationException)
		{
			return 0;
		}
	}
}
