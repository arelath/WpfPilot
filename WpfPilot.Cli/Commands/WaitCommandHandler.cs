namespace WpfPilot.Cli.Commands;

using System;
using System.Collections.Generic;
using System.CommandLine;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using WpfPilot.AppDriverPayload.Commands;
using WpfPilot.Cli.Connection;
using WpfPilot.Cli.Output;
using WpfPilot.Cli.Services;
using WpfPilot.Cli.Targeting;
using WpfPilot.Interop;

public sealed class WaitCommandHandler : CommandHandlerBase
{
	public WaitCommandHandler(
		CliCommonOptions commonOptions,
		CliWaitOptions waitOptions,
		TargetResolver? targetResolver = null,
		ICliAppSessionFactory? sessionFactory = null,
		TreeSnapshotService? treeSnapshotService = null,
		FindSnapshotService? findSnapshotService = null,
		TextWriter? output = null,
		TextWriter? error = null,
		CliResponseFactory? responseFactory = null)
		: base(commonOptions, output, error, responseFactory)
	{
		WaitOptions = waitOptions ?? throw new ArgumentNullException(nameof(waitOptions));
		TargetResolver = targetResolver ?? new TargetResolver();
		SessionFactory = sessionFactory ?? new CliAppSessionFactory();
		TreeSnapshotService = treeSnapshotService ?? new TreeSnapshotService();
		FindSnapshotService = findSnapshotService ?? new FindSnapshotService();
	}

	public override int Invoke(ParseResult parseResult)
	{
		var selector = GetTargetSelector(parseResult);
		var attachOptions = CliAttachOptions.FromParseResult(parseResult, CommonOptions);
		FindSnapshotOptions findOptions;
		WaitCommandOptions commandOptions;
		try
		{
			findOptions = CreateFindOptions(parseResult);
			commandOptions = CreateCommandOptions(selector, attachOptions, findOptions, parseResult);
		}
		catch (ArgumentException ex)
		{
			return WriteError(parseResult, "wait", new CliError("invalid-arguments", ex.Message));
		}

		if (commandOptions.IntervalMs < 0)
			return WriteError(parseResult, "wait", new CliError("invalid-arguments", "`--interval-ms` must be zero or greater.", commandOptions));
		if (commandOptions.MatchCount < 1)
			return WriteError(parseResult, "wait", new CliError("invalid-arguments", "`--match-count` must be one or greater.", commandOptions));

		try
		{
			using var session = SessionFactory.Attach(selector, attachOptions, TargetResolver);
			var stopwatch = Stopwatch.StartNew();
			var attempts = 0;
			FindSnapshotResult? lastResult = null;
			while (stopwatch.ElapsedMilliseconds <= attachOptions.TimeoutMs)
			{
				attempts++;
				var tree = FetchTree(session, attachOptions.TimeoutMs, GetPropertyNames(findOptions));
				lastResult = FindSnapshotService.Find(tree, findOptions);
				if (lastResult.TotalMatches >= commandOptions.MatchCount)
				{
					return WriteSuccess(parseResult, "wait", session.Target, new WaitCommandResult(
						true,
						attempts,
						stopwatch.ElapsedMilliseconds,
						lastResult.TotalMatches,
						lastResult.Matches));
				}

				var remaining = attachOptions.TimeoutMs - stopwatch.ElapsedMilliseconds;
				if (remaining <= 0)
					break;

				Thread.Sleep((int) Math.Min(commandOptions.IntervalMs, remaining));
			}

			var timeoutData = new WaitCommandResult(
				false,
				attempts,
				stopwatch.ElapsedMilliseconds,
				lastResult?.TotalMatches ?? 0,
				lastResult?.Matches ?? Array.Empty<TreeNodeResult>());
			if (commandOptions.RequireMatch)
				return WriteError(parseResult, "wait", new CliError("no-match", "No visual tree nodes matched before the wait timed out.", commandOptions), session.Target);

			return WriteSuccess(parseResult, "wait", session.Target, timeoutData);
		}
		catch (TargetResolutionException ex)
		{
			return WriteError(parseResult, "wait", new CliError(ex.Code, ex.Message, commandOptions));
		}
		catch (CliAppSessionException ex)
		{
			return WriteError(parseResult, "wait", new CliError(ex.Code, ex.Message, commandOptions));
		}
		catch (TimeoutException ex)
		{
			return WriteError(parseResult, "wait", new CliError("command-timeout", ex.Message, commandOptions));
		}
		catch (InvalidOperationException ex) when (ex.Message.StartsWith("App has exited.", StringComparison.Ordinal))
		{
			return WriteError(parseResult, "wait", new CliError("target-exited", ex.Message, commandOptions));
		}
	}

	private TreeSnapshotResult FetchTree(ICliAppSession session, int timeoutMs, IReadOnlyList<string> propertyNames)
	{
		var command = CliAppSession.CreateCommand(nameof(GetVisualTreeCommand));
		command["AsSnapshot"] = true;
		command["PropNames"] = propertyNames;
		command["TimeoutMs"] = timeoutMs;
		object? response = session.Send(command, timeoutMs);
		if (!VisualTreeResponseReader.TryReadSnapshot(response, propertyNames, out VisualTreeSnapshot snapshot))
			throw new CliAppSessionException("protocol-error", "The target returned an unexpected visual tree response.");

		return TreeSnapshotService.Shape(snapshot, new TreeSnapshotOptions("flat", -1, int.MaxValue, IncludeHidden: true));
	}

	private FindSnapshotOptions CreateFindOptions(ParseResult parseResult)
	{
		return new FindSnapshotOptions(
			parseResult.GetValue(WaitOptions.Type),
			parseResult.GetValue(WaitOptions.TypeContains),
			parseResult.GetValue(WaitOptions.Name),
			parseResult.GetValue(WaitOptions.AutomationId),
			parseResult.GetValue(WaitOptions.Text),
			FindCommandHandler.ParsePropertyFilters(parseResult.GetValue(WaitOptions.PropertyEquals)),
			FindCommandHandler.ParsePropertyFilters(parseResult.GetValue(WaitOptions.PropertyContains)),
			FindCommandHandler.ParsePropertyFilters(parseResult.GetValue(WaitOptions.PropertyRegex)),
			parseResult.GetValue(WaitOptions.Visible),
			parseResult.GetValue(WaitOptions.Enabled),
			parseResult.GetValue(WaitOptions.CaseSensitive),
			int.MaxValue,
			IncludePath: true,
			IncludeProperties: true);
	}

	private WaitCommandOptions CreateCommandOptions(
		TargetSelector selector,
		CliAttachOptions attachOptions,
		FindSnapshotOptions findOptions,
		ParseResult parseResult)
	{
		return new WaitCommandOptions(
			selector,
			attachOptions.TimeoutMs,
			attachOptions.AllowInject,
			attachOptions.PipeId,
			findOptions.Type,
			findOptions.TypeContains,
			findOptions.Name,
			findOptions.AutomationId,
			findOptions.Text,
			parseResult.GetValue(WaitOptions.PropertyEquals),
			parseResult.GetValue(WaitOptions.PropertyContains),
			parseResult.GetValue(WaitOptions.PropertyRegex),
			findOptions.RequireVisible,
			findOptions.RequireEnabled,
			findOptions.CaseSensitive,
			parseResult.GetValue(WaitOptions.IntervalMs),
			parseResult.GetValue(WaitOptions.MatchCount),
			parseResult.GetValue(WaitOptions.RequireMatch));
	}

	private IReadOnlyList<string> GetPropertyNames(FindSnapshotOptions options)
	{
		var propertyNames = new HashSet<string>(TreeCommandHandler.DefaultPropertyNames, StringComparer.Ordinal)
		{
			"IsVisible",
			"IsEnabled",
		};

		foreach (var propertyName in options.PropertyEquals.Keys.Concat(options.PropertyContains.Keys).Concat(options.PropertyRegex.Keys))
			propertyNames.Add(propertyName);

		return propertyNames.ToArray();
	}

	private CliWaitOptions WaitOptions { get; }
	private TargetResolver TargetResolver { get; }
	private ICliAppSessionFactory SessionFactory { get; }
	private TreeSnapshotService TreeSnapshotService { get; }
	private FindSnapshotService FindSnapshotService { get; }
}

public sealed record WaitCommandOptions(
	TargetSelector Target,
	int TimeoutMs,
	bool AllowInject,
	string? PipeId,
	string? Type,
	string? TypeContains,
	string? Name,
	string? AutomationId,
	string? Text,
	string? PropertyEquals,
	string? PropertyContains,
	string? PropertyRegex,
	bool RequireVisible,
	bool RequireEnabled,
	bool CaseSensitive,
	int IntervalMs,
	int MatchCount,
	bool RequireMatch);

public sealed record WaitCommandResult(
	bool Matched,
	int Attempts,
	long ElapsedMs,
	int MatchCount,
	IReadOnlyList<TreeNodeResult> Matches);
