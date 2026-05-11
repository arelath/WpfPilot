namespace WpfPilot.Cli.Connection;

using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Threading;
using Newtonsoft.Json.Linq;
using WpfPilot;
using WpfPilot.AppDriverPayload.Commands;
using WpfPilot.Cli.Targeting;
using WpfPilot.Contracts;
using WpfPilot.Interop;
using WpfPilot.Utility;

public sealed class CliAppSession : ICliStreamingAppSession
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
		var process = GetProcessForTarget(target);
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
			hello = session.Send(new HelloCommandRequest(options.TimeoutMs).ToDictionary(), options.TimeoutMs);
		}
		catch (Retry.RetryException ex)
		{
			throw new CliAppSessionException("pipe-failed", ex.Message);
		}
		catch (AggregateException ex)
		{
			if (TryGetCliAppSessionException(ex, out var sessionException))
				throw sessionException;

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
			if (TryGetCliAppSessionException(ex, out var sessionException))
				throw sessionException;

			throw new CliAppSessionException("pipe-failed", ex.GetBaseException().Message);
		}
		catch (InvalidOperationException ex)
		{
			throw MapInvalidOperationException(ex);
		}
	}

	public ICliStreamConnection StartStream(IReadOnlyDictionary<string, object> command, int timeoutMs)
	{
		if (Disposed)
			throw new ObjectDisposedException(nameof(CliAppSession));

		try
		{
			var pipe = CreateConnectedPipe();
			return new CliStreamConnection(pipe, command, timeoutMs);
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
			if (TryGetCliAppSessionException(ex, out var sessionException))
				throw sessionException;

			throw new CliAppSessionException("pipe-failed", ex.GetBaseException().Message);
		}
		catch (InvalidOperationException ex)
		{
			throw MapInvalidOperationException(ex);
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
			[ProtocolConstants.Properties.Kind] = kind,
		};
	}

	private Process Process { get; }
	private WpfProcess WpfProcess { get; }
	private CliAttachOptions Options { get; }
	private string DllRootDirectory { get; }
	private int ConnectTimeoutMs { get; }
	private bool Disposed { get; set; }

	private static Process GetProcessForTarget(TargetInfo target)
	{
		try
		{
			return Process.GetProcessById(target.Pid);
		}
		catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
		{
			throw new CliAppSessionException("target-exited", $"Target process {target.Pid} exited before the CLI could attach.");
		}
	}

	private NamedPipeClient CreateChannel()
	{
		try
		{
			var connectRetryCount = Options.AllowInject
				? 2
				: Math.Max(2, Math.Min(20, Options.TimeoutMs / Math.Max(1, ConnectTimeoutMs)));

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
						throw new TimeoutException("Reusable target pipe is not active and injection is disabled.");

					WpfProcess.Refresh();
					InjectReusablePayload();
				},
				ConnectTimeoutMs,
				connectRetryCount);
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

	private NamedPipeClientStream CreateConnectedPipe()
	{
		NamedPipeClientStream? pipe = null;
		try
		{
			Retry.With(() =>
			{
				Process.Refresh();
				if (Process.HasExited)
					throw new InvalidOperationException("App has exited.");

				pipe?.Dispose();
				pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut);
				try
				{
					pipe.Connect(ConnectTimeoutMs);
				}
				catch (TimeoutException)
				{
					if (!Options.AllowInject)
						throw new Retry.RetryException("Reusable target pipe is not active and injection is disabled.");

					WpfProcess.Refresh();
					InjectReusablePayload();
					throw;
				}
			}, retryIntervalMs: 1, retryCount: 2);

			return pipe!;
		}
		catch
		{
			pipe?.Dispose();
			throw;
		}
	}

	private static object? GetResponseValue(object response, string name)
	{
		if (response is IReadOnlyDictionary<string, object> dictionary &&
			dictionary.TryGetValue(name, out var dictionaryValue))
		{
			return dictionaryValue;
		}

		if (response is IDictionary nonGenericDictionary)
		{
			foreach (DictionaryEntry entry in nonGenericDictionary)
			{
				if (string.Equals(entry.Key?.ToString(), name, StringComparison.Ordinal))
					return entry.Value;
			}
		}

		if (response is JObject jObject && jObject.TryGetValue(name, StringComparison.Ordinal, out var token))
			return token is JValue jValue ? jValue.Value : token;

		return WpfPilot.Utility.WpfUtility.PropInfo.GetPropertyValue(response, name);
	}

	private void InjectReusablePayload()
	{
		try
		{
			Injector.InjectAppDriver(WpfProcess, PipeName, DllRootDirectory, "mode=ReusableCli");
		}
		catch (NotImplementedException ex)
		{
			throw new CliAppSessionException("unsupported-target", ex.Message);
		}
		catch (Exception ex)
		{
			throw new CliAppSessionException("injection-failed", ex.Message);
		}
	}

	private static CliAppSessionException MapInvalidOperationException(InvalidOperationException exception)
	{
		if (exception.Message.StartsWith("App has exited.", StringComparison.Ordinal))
			return new CliAppSessionException("target-exited", exception.Message);

		if (exception.Message.StartsWith("An error response was received from the app.", StringComparison.Ordinal))
			return new CliAppSessionException("protocol-error", exception.Message);

		if (exception.Message.StartsWith("Failed to read response from the app.", StringComparison.Ordinal))
			return new CliAppSessionException("pipe-failed", exception.Message);

		return new CliAppSessionException("protocol-error", exception.Message);
	}

	private static bool TryGetCliAppSessionException(AggregateException exception, out CliAppSessionException sessionException)
	{
		sessionException = exception.Flatten().InnerExceptions.OfType<CliAppSessionException>().FirstOrDefault()!;
		return sessionException is not null;
	}

	private sealed class CliStreamConnection : ICliStreamConnection
	{
		public CliStreamConnection(NamedPipeClientStream pipe, IReadOnlyDictionary<string, object> command, int timeoutMs)
		{
			Pipe = pipe ?? throw new ArgumentNullException(nameof(pipe));
			Send(command);
			InitialResponse = ReadRequiredDirect(timeoutMs);
			ReaderThread = new Thread(ReadLoop)
			{
				IsBackground = true,
				Name = $"{nameof(CliAppSession)}StreamReader",
			};
			ReaderThread.Start();
		}

		public void Dispose()
		{
			Incoming.CompleteAdding();
			DisposeIgnoringPipeClosure(Pipe);
			ReaderThread.Join(100);
		}

		public dynamic? ReadNext(int timeoutMs)
		{
			var frame = ReadFrame(timeoutMs);
			return frame.HasFrame ? frame.Message : null;
		}

		public dynamic? Stop(string subscriptionId, int timeoutMs)
		{
			Send(new StopSendingCommandRequest(subscriptionId).ToDictionary());
			var stopAt = DateTimeOffset.UtcNow.AddMilliseconds(timeoutMs);
			while (DateTimeOffset.UtcNow < stopAt)
			{
				var remaining = Math.Max(1, (int) (stopAt - DateTimeOffset.UtcNow).TotalMilliseconds);
				var response = ReadNext(remaining);
				if (response is null || GetResponseValue(response, ProtocolConstants.Properties.Status) is not null)
					return response;
			}

			throw new TimeoutException("The operation has timed out.");
		}

		public dynamic InitialResponse { get; }

		private void Send(IReadOnlyDictionary<string, object> command)
		{
			MessagePacker.WriteFrame(Pipe, command);
		}

		private dynamic ReadRequired(int timeoutMs)
		{
			var frame = ReadFrame(timeoutMs);
			if (!frame.HasFrame)
				throw new InvalidOperationException("Failed to read response from the app. This is usually caused by the app crashing.");

			var response = frame.Message!;
			var error = GetResponseValue(response, ProtocolConstants.Properties.Error);
			if (error is not null)
				throw new InvalidOperationException($"An error response was received from the app.\n{error}");

			return response;
		}

		private MessagePacker.MessageFrame ReadFrame(int timeoutMs)
		{
			if (Incoming.TryTake(out var frame, timeoutMs))
				return frame;

			if (Incoming.IsCompleted)
				return MessagePacker.MessageFrame.None;

			throw new TimeoutException("The operation has timed out.");
		}

		private dynamic ReadRequiredDirect(int timeoutMs)
		{
			var frame = ReadFrameDirect(timeoutMs);
			if (!frame.HasFrame)
				throw new InvalidOperationException("Failed to read response from the app. This is usually caused by the app crashing.");

			var response = frame.Message!;
			var error = GetResponseValue(response, ProtocolConstants.Properties.Error);
			if (error is not null)
				throw new InvalidOperationException($"An error response was received from the app.\n{error}");

			return response;
		}

		private MessagePacker.MessageFrame ReadFrameDirect(int timeoutMs)
		{
			var readTask = System.Threading.Tasks.Task.Run(() => MessagePacker.ReadFrame(Pipe));
			var completedTask = System.Threading.Tasks.Task.WhenAny(readTask, System.Threading.Tasks.Task.Delay(timeoutMs)).ConfigureAwait(false).GetAwaiter().GetResult();
			if (completedTask == readTask)
				return readTask.ConfigureAwait(false).GetAwaiter().GetResult();

			throw new TimeoutException("The operation has timed out.");
		}

		private void ReadLoop()
		{
			try
			{
				while (true)
				{
					var frame = MessagePacker.ReadFrame(Pipe);
					if (!frame.HasFrame)
						break;

					Incoming.Add(frame);
				}
			}
			catch (ObjectDisposedException)
			{
			}
			catch (IOException)
			{
			}
			catch (InvalidOperationException)
			{
			}
			finally
			{
				Incoming.CompleteAdding();
			}
		}

		private static Dictionary<string, object> CreateCommand(string kind, string subscriptionId)
		{
			return new Dictionary<string, object>
			{
				[ProtocolConstants.Properties.Kind] = kind,
				[ProtocolConstants.Properties.SubscriptionId] = subscriptionId,
			};
		}

		private static void DisposeIgnoringPipeClosure(IDisposable disposable)
		{
			try
			{
				disposable.Dispose();
			}
			catch (IOException)
			{
			}
			catch (ObjectDisposedException)
			{
			}
			catch (InvalidOperationException)
			{
			}
		}

		private NamedPipeClientStream Pipe { get; }
		private BlockingCollection<MessagePacker.MessageFrame> Incoming { get; } = new BlockingCollection<MessagePacker.MessageFrame>();
		private Thread ReaderThread { get; }
	}
}
