namespace WpfPilot.Interop;

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using WpfPilot.Contracts;
using WpfPilot.Utility;
using WpfPilot.Utility.WpfUtility;
using static WpfPilot.Utility.Retry;

internal sealed class NamedPipeClient : IDisposable
{
	public NamedPipeClient(string pipeName, Func<int?> getProcessExitCode, Action reinject, int connectTimeoutMs = 10_000, int connectRetryCount = 10)
	{
		PipeName = pipeName;
		Pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut);
		GetProcessExitCode = getProcessExitCode;
		Reinject = reinject;
		ConnectTimeoutMs = connectTimeoutMs;
		Retry.With(() =>
		{
			try
			{
				Pipe.Connect(ConnectTimeoutMs);
			}
			catch (TimeoutException)
			{
				Reinject();
			}
		}, retryIntervalMs: 1, retryCount: connectRetryCount);
	}

	public void Dispose()
	{
		Pipe.Dispose();
	}

	public dynamic? GetResponse(object command, int timeoutMs = 10_000, bool returnOnCleanExit = false)
	{
		_ = command ?? throw new ArgumentNullException(nameof(command));

		var exitCode = GetProcessExitCode();
		ProcessUtility.ThrowOnAppErrorCode(exitCode, PipeName);

		if (exitCode == 0)
		{
			if (returnOnCleanExit)
				return null;
			else
				throw new InvalidOperationException($"App has exited.");
		}

		object? response = null;
		Retry.With(() =>
		{
			ProcessUtility.ThrowOnAppErrorCode(GetProcessExitCode(), PipeName);
			if (returnOnCleanExit && GetProcessExitCode() == 0)
				return;

			// Connection was severed and we need to reconnect.
			// This can happen if the app has multiple screens, for example a login window that then launches the main window.
			if (!Pipe.IsConnected)
			{
				Log.Info("Pipe is reconnecting.");
				Reinject();

				if (returnOnCleanExit && GetProcessExitCode() == 0)
					return;

				Pipe.Connect(ConnectTimeoutMs);
				ProcessUtility.ThrowOnAppErrorCode(GetProcessExitCode(), PipeName);
			}

			TimeoutAfter(MessagePacker.WriteFrameAsync(Pipe, command), TimeSpan.FromSeconds(10))
				.ConfigureAwait(false)
				.GetAwaiter()
				.GetResult();

			ProcessUtility.ThrowOnAppErrorCode(GetProcessExitCode(), PipeName);
			if (returnOnCleanExit && GetProcessExitCode() == 0)
				return;

			var responseFrame = TimeoutAfter(MessagePacker.ReadFrameAsync(Pipe), TimeSpan.FromMilliseconds(timeoutMs + 1_000))
				.ConfigureAwait(false)
				.GetAwaiter()
				.GetResult();
			if (!responseFrame.HasFrame)
				throw new InvalidOperationException("Failed to read response from the app. This is usually caused by the app crashing.");

			response = responseFrame.Message;

			if (returnOnCleanExit && GetProcessExitCode() == 0)
				return;
		}, retryIntervalMs: 1000, retryCount: 20);

		if (response is not null && TryGetError(response, out string error))
			throw new InvalidOperationException($"An error response was received from the app.\n{error}");

		ProcessUtility.ThrowOnAppErrorCode(GetProcessExitCode(), PipeName);

		return response;
	}

	private static bool TryGetError(object response, out string error)
	{
		if (TryGetDictionaryValue(response, ProtocolConstants.Properties.Error, out var value) && value is not null)
		{
			error = value.ToString() ?? string.Empty;
			return true;
		}

		if (response is JObject jObject && jObject.TryGetValue(ProtocolConstants.Properties.Error, StringComparison.Ordinal, out var token))
		{
			var tokenValue = token is JValue jValue ? jValue.Value : token;
			if (tokenValue is not null)
			{
				error = tokenValue.ToString() ?? string.Empty;
				return true;
			}
		}

		if (PropInfo.HasProperty(response, ProtocolConstants.Properties.Error))
		{
			var propertyValue = PropInfo.GetPropertyValue(response, ProtocolConstants.Properties.Error);
			if (propertyValue is not null)
			{
				error = propertyValue.ToString() ?? string.Empty;
				return true;
			}
		}

		error = string.Empty;
		return false;
	}

	private static bool TryGetDictionaryValue(object value, string name, out object? result)
	{
		if (value is IReadOnlyDictionary<string, object> readOnlyDictionary &&
			readOnlyDictionary.TryGetValue(name, out result))
		{
			return true;
		}

		if (value is IDictionary<string, object> dictionary &&
			dictionary.TryGetValue(name, out result))
		{
			return true;
		}

		if (value is IDictionary nonGenericDictionary)
		{
			foreach (object? entryObject in nonGenericDictionary)
			{
				if (!(entryObject is DictionaryEntry entry))
					continue;

				if (string.Equals(entry.Key?.ToString(), name, StringComparison.Ordinal))
				{
					result = entry.Value;
					return true;
				}
			}
		}

		result = null;
		return false;
	}

	// https://stackoverflow.com/a/22078975
	private static async Task<TResult> TimeoutAfter<TResult>(Task<TResult> task, TimeSpan timeout)
	{
		using var timeoutCancellationTokenSource = new CancellationTokenSource();
		var completedTask = await Task.WhenAny(task, Task.Delay(timeout, timeoutCancellationTokenSource.Token));
		if (completedTask == task)
		{
			timeoutCancellationTokenSource.Cancel();
			return await task; // Very important in order to propagate exceptions
		}
		else
		{
			throw new TimeoutException("The operation has timed out.");
		}
	}

	private static async Task TimeoutAfter(Task task, TimeSpan timeout)
	{
		using var timeoutCancellationTokenSource = new CancellationTokenSource();
		var completedTask = await Task.WhenAny(task, Task.Delay(timeout, timeoutCancellationTokenSource.Token));
		if (completedTask == task)
		{
			timeoutCancellationTokenSource.Cancel();
			await task; // Very important in order to propagate exceptions
			return;
		}

		throw new TimeoutException("The operation has timed out.");
	}

	private Action Reinject { get; }
	private string PipeName { get; }
	private NamedPipeClientStream Pipe { get; }
	private Func<int?> GetProcessExitCode { get; }
	private int ConnectTimeoutMs { get; }
}
