namespace WpfPilot.Cli.Commands;

using System;
using System.Collections.Generic;
using System.CommandLine;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using WpfPilot.Cli.Connection;
using WpfPilot.Cli.Output;
using WpfPilot.Cli.Protocol;
using WpfPilot.Cli.Targeting;
using WpfPilot.Cli.Utilities;
using WpfPilot.Utility.WpfUtility;

public sealed class StreamCommandHandler : CommandHandlerBase
{
	public StreamCommandHandler(
		CliCommonOptions commonOptions,
		CliStreamOptions streamOptions,
		string commandName,
		string? streamKind,
		TargetResolver? targetResolver = null,
		ICliAppSessionFactory? sessionFactory = null,
		TextWriter? output = null,
		TextWriter? error = null,
		CliResponseFactory? responseFactory = null,
		CancellationToken? cancellationToken = null)
		: base(commonOptions, output, error, responseFactory)
	{
		StreamOptions = streamOptions ?? throw new ArgumentNullException(nameof(streamOptions));
		CommandName = commandName;
		StreamKind = streamKind;
		TargetResolver = targetResolver ?? new TargetResolver();
		SessionFactory = sessionFactory ?? new CliAppSessionFactory();
		ExternalCancellationToken = cancellationToken;
	}

	public override int Invoke(ParseResult parseResult)
	{
		var selector = GetTargetSelector(parseResult);
		var attachOptions = CliAttachOptions.FromParseResult(parseResult, CommonOptions);
		var commandOptions = CreateOptions(parseResult, selector, attachOptions);

		if (selector.SelectorCount == 0)
			return WriteError(parseResult, CommandName, new CliError("invalid-arguments", "A target selector is required. Use --pid, --process, or --window-title.", commandOptions));

		if (selector.SelectorCount > 1)
			return WriteError(parseResult, CommandName, new CliError("invalid-arguments", "Use exactly one target selector: --pid, --process, or --window-title.", commandOptions));

		if (string.IsNullOrWhiteSpace(StreamKind))
			return WriteError(parseResult, CommandName, new CliError("invalid-arguments", "Choose a stream kind: visual-tree, visual-tree-delta, screenshot, or event-log.", commandOptions));

		if (commandOptions.IntervalMs < 50)
			return WriteError(parseResult, CommandName, new CliError("invalid-arguments", "--interval-ms must be at least 50.", commandOptions));

		try
		{
			using var session = SessionFactory.Attach(selector, attachOptions, TargetResolver);
			if (session is not ICliStreamingAppSession streamingSession)
				return WriteError(parseResult, CommandName, new CliError("protocol-error", "The selected session does not support streaming.", commandOptions), session.Target);

			var request = new StartSendingRequest(StreamKind!, commandOptions.IntervalMs, commandOptions.Properties, commandOptions.ImageFormat, commandOptions.TargetId);
			using var stream = streamingSession.StartStream(request.ToCommand(), attachOptions.TimeoutMs);
			var subscriptionId = GetResponseValue(stream.InitialResponse, "SubscriptionId")?.ToString();
			if (string.IsNullOrWhiteSpace(subscriptionId))
				return WriteError(parseResult, CommandName, new CliError("protocol-error", "The target returned an unexpected stream start response.", commandOptions), session.Target);

			var outputOptions = new CliOutputOptions(parseResult.GetValue(CommonOptions.Format), parseResult.GetValue(CommonOptions.Pretty));
			Output.Write(ResponseFactory.Success(CommandName, session.Target, stream.InitialResponse), outputOptions);

			using var cancellation = ExternalCancellationToken.HasValue ? null : Cancellation.CreateConsoleCancellationScope();
			var cancellationToken = ExternalCancellationToken ?? cancellation!.Token;
			var stopAt = commandOptions.DurationMs > 0 ?
				DateTimeOffset.UtcNow.AddMilliseconds(commandOptions.DurationMs) :
				DateTimeOffset.MaxValue;

			while (!cancellationToken.IsCancellationRequested && DateTimeOffset.UtcNow < stopAt)
			{
				var readTimeout = ComputeReadTimeout(attachOptions.TimeoutMs, stopAt);
				if (readTimeout <= 0)
					break;

				dynamic? message;
				try
				{
					message = stream.ReadNext(readTimeout);
				}
				catch (TimeoutException) when (commandOptions.DurationMs > 0)
				{
					break;
				}

				if (message is null)
					break;

				Output.Write(
					ResponseFactory.Success(CommandName, session.Target, new StreamEnvelope(StreamKind!, message)),
					outputOptions);
			}

			var stopped = StopStreamWithTimeout(stream, subscriptionId!, attachOptions.TimeoutMs);
			if (stopped is not null)
				Output.Write(ResponseFactory.Success(CommandName, session.Target, stopped), outputOptions);

			return 0;
		}
		catch (TargetResolutionException ex)
		{
			return WriteError(parseResult, CommandName, new CliError(ex.Code, ex.Message, commandOptions));
		}
		catch (CliAppSessionException ex)
		{
			return WriteError(parseResult, CommandName, new CliError(ex.Code, ex.Message, commandOptions));
		}
		catch (TimeoutException ex)
		{
			return WriteError(parseResult, CommandName, new CliError("command-timeout", ex.Message, commandOptions));
		}
		catch (InvalidOperationException ex) when (ex.Message.StartsWith("App has exited.", StringComparison.Ordinal))
		{
			return WriteError(parseResult, CommandName, new CliError("target-exited", ex.Message, commandOptions));
		}
	}

	private StreamCommandOptions CreateOptions(ParseResult parseResult, TargetSelector selector, CliAttachOptions attachOptions)
	{
		return new StreamCommandOptions(
			StreamKind ?? string.Empty,
			selector,
			attachOptions.TimeoutMs,
			attachOptions.AllowInject,
			attachOptions.PipeId,
			parseResult.GetValue(StreamOptions.DurationMs),
			parseResult.GetValue(StreamOptions.IntervalMs),
			GetPropertyNames(parseResult),
			parseResult.GetValue(StreamOptions.TargetId),
			parseResult.GetValue(StreamOptions.ImageFormat) ?? "png");
	}

	private IReadOnlyList<string> GetPropertyNames(ParseResult parseResult)
	{
		return (parseResult.GetValue(StreamOptions.Properties) ?? string.Join(",", TreeCommandHandler.DefaultPropertyNames))
			.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
			.Select(x => x.Trim())
			.Where(x => x.Length != 0)
			.Distinct(StringComparer.Ordinal)
			.ToArray();
	}

	private static int ComputeReadTimeout(int commandTimeoutMs, DateTimeOffset stopAt)
	{
		var remaining = stopAt == DateTimeOffset.MaxValue ?
			commandTimeoutMs :
			(int) Math.Max(1, (stopAt - DateTimeOffset.UtcNow).TotalMilliseconds);

		return Math.Max(1, Math.Min(commandTimeoutMs, remaining));
	}

	private static dynamic? StopStreamWithTimeout(ICliStreamConnection stream, string subscriptionId, int timeoutMs)
	{
		var boundedTimeoutMs = Math.Max(1, Math.Min(timeoutMs, 2_000));
		var stopTask = Task.Run(() => stream.Stop(subscriptionId, boundedTimeoutMs));
		if (!stopTask.Wait(boundedTimeoutMs))
			return null;

		return stopTask.GetAwaiter().GetResult();
	}

	private static object? GetResponseValue(object response, string name)
	{
		if (response is IReadOnlyDictionary<string, object> dictionary &&
			dictionary.TryGetValue(name, out var dictionaryValue))
		{
			return dictionaryValue;
		}

		return PropInfo.GetPropertyValue(response, name);
	}

	private CliStreamOptions StreamOptions { get; }
	private string CommandName { get; }
	private string? StreamKind { get; }
	private TargetResolver TargetResolver { get; }
	private ICliAppSessionFactory SessionFactory { get; }
	private CancellationToken? ExternalCancellationToken { get; }
}

public sealed record StreamCommandOptions(
	string StreamKind,
	TargetSelector Target,
	int TimeoutMs,
	bool AllowInject,
	string? PipeId,
	int DurationMs,
	int IntervalMs,
	IReadOnlyList<string> Properties,
	string? TargetId,
	string ImageFormat);
