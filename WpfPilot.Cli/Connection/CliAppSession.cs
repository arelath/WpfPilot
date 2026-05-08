namespace WpfPilot.Cli.Connection;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using WpfPilot;
using WpfPilot.AppDriverPayload.Commands;
using WpfPilot.Cli.Targeting;
using WpfPilot.Interop;
using WpfPilot.Utility;

public sealed class CliAppSession : ICliAppSession
{
	private CliAppSession(
		TargetInfo target,
		Process process,
		WpfProcess wpfProcess,
		string pipeName,
		CliAttachOptions options,
		string dllRootDirectory,
		int connectTimeoutMs)
	{
		Target = target;
		Process = process;
		WpfProcess = wpfProcess;
		PipeName = pipeName;
		Options = options;
		DllRootDirectory = dllRootDirectory;
		ConnectTimeoutMs = connectTimeoutMs;
	}

	public static CliAppSession Attach(
		TargetSelector selector,
		CliAttachOptions options,
		TargetResolver? targetResolver = null)
	{
		_ = selector ?? throw new ArgumentNullException(nameof(selector));
		_ = options ?? throw new ArgumentNullException(nameof(options));

		var resolver = targetResolver ?? new TargetResolver();
		var target = resolver.Resolve(selector);
		var pipeName = CliPipeName.ForProcess(target.Pid, options.PipeId);
		var process = Process.GetProcessById(target.Pid);
		var wpfProcess = new WpfProcess(process);
		var dllRootDirectory = Path.GetDirectoryName(typeof(AppDriver).Assembly.Location);
		var connectTimeoutMs = Math.Max(1, Math.Min(options.TimeoutMs, 500));

		var session = new CliAppSession(
			target,
			process,
			wpfProcess,
			pipeName,
			options,
			dllRootDirectory ?? AppContext.BaseDirectory,
			connectTimeoutMs);

		dynamic hello;
		try
		{
			hello = session.Send(CreateCommand(nameof(HelloCommand)), options.TimeoutMs);
		}
		catch (Retry.RetryException ex)
		{
			throw new CliAppSessionException("pipe-failed", ex.Message);
		}
		catch (AggregateException ex)
		{
			throw new CliAppSessionException("pipe-failed", ex.GetBaseException().Message);
		}

		if (Convert.ToInt32(GetResponseValue(hello!, "ProtocolVersion")) != HelloCommand.ProtocolVersion)
			throw new CliAppSessionException("protocol-error", "The target payload protocol version is not compatible with this CLI.");

		session.Hello = hello;
		return session;
	}

	public void Dispose()
	{
		Disposed = true;
	}

	public dynamic Send(IReadOnlyDictionary<string, object> command, int timeoutMs)
	{
		if (Disposed)
			throw new ObjectDisposedException(nameof(CliAppSession));

		try
		{
			using var channel = CreateChannel();
			return channel.GetResponse(command, timeoutMs)!;
		}
		catch (Retry.RetryException ex)
		{
			throw new CliAppSessionException("pipe-failed", ex.Message);
		}
		catch (AggregateException ex) when (ex.GetBaseException() is TimeoutException timeoutException)
		{
			throw timeoutException;
		}
		catch (AggregateException ex)
		{
			throw new CliAppSessionException("pipe-failed", ex.GetBaseException().Message);
		}
	}

	public TargetInfo Target { get; }
	public string PipeName { get; }
	public dynamic Hello { get; private set; } = null!;
	public bool IsReusable => Convert.ToBoolean(GetResponseValue(Hello, "IsReusable"));

	public static Dictionary<string, object> CreateCommand(string kind)
	{
		return new Dictionary<string, object>
		{
			["Kind"] = kind,
		};
	}

	private Process Process { get; }
	private WpfProcess WpfProcess { get; }
	private CliAttachOptions Options { get; }
	private string DllRootDirectory { get; }
	private int ConnectTimeoutMs { get; }
	private bool Disposed { get; set; }

	private NamedPipeClient CreateChannel()
	{
		try
		{
			return new NamedPipeClient(
				PipeName,
				getProcessExitCode: () =>
				{
					Process.Refresh();
					return Process.HasExited ? 0 : null;
				},
				reinject: () =>
				{
					if (!Options.AllowInject)
						throw new Retry.RetryException("Reusable target pipe is not active and injection is disabled.");

					WpfProcess.Refresh();
					Injector.InjectAppDriver(WpfProcess, PipeName, DllRootDirectory, "mode=ReusableCli");
				},
				ConnectTimeoutMs,
				connectRetryCount: 2);
		}
		catch (Retry.RetryException ex)
		{
			throw new CliAppSessionException("pipe-failed", ex.Message);
		}
		catch (AggregateException ex)
		{
			throw new CliAppSessionException("pipe-failed", ex.GetBaseException().Message);
		}
	}

	private static object? GetResponseValue(object response, string name)
	{
		if (response is IReadOnlyDictionary<string, object> dictionary &&
			dictionary.TryGetValue(name, out var dictionaryValue))
		{
			return dictionaryValue;
		}

		return WpfPilot.Utility.WpfUtility.PropInfo.GetPropertyValue(response, name);
	}
}
