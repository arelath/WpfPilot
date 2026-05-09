namespace WpfPilot.Cli.Commands;

using System;
using System.Collections.Generic;
using System.CommandLine;
using System.IO;
using System.Linq;
using WpfPilot.AppDriverPayload.Commands;
using WpfPilot.Cli.Connection;
using WpfPilot.Cli.Output;
using WpfPilot.Cli.Services;
using WpfPilot.Cli.Targeting;
using WpfPilot.Interop;

public sealed class FindCommandHandler : CommandHandlerBase
{
	public FindCommandHandler(
		CliCommonOptions commonOptions,
		CliFindOptions findOptions,
		TargetResolver? targetResolver = null,
		ICliAppSessionFactory? sessionFactory = null,
		TreeSnapshotService? treeSnapshotService = null,
		FindSnapshotService? findSnapshotService = null,
		TextWriter? output = null,
		TextWriter? error = null,
		CliResponseFactory? responseFactory = null)
		: base(commonOptions, output, error, responseFactory)
	{
		FindOptions = findOptions ?? throw new ArgumentNullException(nameof(findOptions));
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
		FindCommandOptions commandOptions;
		try
		{
			findOptions = CreateFindOptions(parseResult);
			commandOptions = CreateCommandOptions(selector, attachOptions, findOptions, parseResult);
		}
		catch (ArgumentException ex)
		{
			return WriteError(parseResult, "find", new CliError("invalid-arguments", ex.Message));
		}

		try
		{
			using var session = SessionFactory.Attach(selector, attachOptions, TargetResolver);
			var command = CliAppSession.CreateCommand(nameof(GetVisualTreeCommand));
			var propertyNames = GetPropertyNames(findOptions);
			command["AsSnapshot"] = true;
			command["PropNames"] = propertyNames;
			command["TimeoutMs"] = attachOptions.TimeoutMs;
			object? response = session.Send(command, attachOptions.TimeoutMs);

			if (!VisualTreeResponseReader.TryReadSnapshot(response, propertyNames, out VisualTreeSnapshot snapshot))
				return WriteError(parseResult, "find", new CliError("protocol-error", "The target returned an unexpected visual tree response.", commandOptions), session.Target);

			var tree = TreeSnapshotService.Shape(snapshot, new TreeSnapshotOptions("flat", -1, int.MaxValue, IncludeHidden: true));
			var data = FindSnapshotService.Find(tree, findOptions);
			if (data.Count == 0 && parseResult.GetValue(FindOptions.RequireMatch))
				return WriteError(parseResult, "find", new CliError("no-match", "No visual tree nodes matched the requested filters.", commandOptions), session.Target);

			return WriteSuccess(parseResult, "find", session.Target, data);
		}
		catch (TargetResolutionException ex)
		{
			return WriteError(parseResult, "find", new CliError(ex.Code, ex.Message, commandOptions));
		}
		catch (CliAppSessionException ex)
		{
			return WriteError(parseResult, "find", new CliError(ex.Code, ex.Message, commandOptions));
		}
		catch (TimeoutException ex)
		{
			return WriteError(parseResult, "find", new CliError("command-timeout", ex.Message, commandOptions));
		}
		catch (InvalidOperationException ex) when (ex.Message.StartsWith("App has exited.", StringComparison.Ordinal))
		{
			return WriteError(parseResult, "find", new CliError("target-exited", ex.Message, commandOptions));
		}
	}

	private FindSnapshotOptions CreateFindOptions(ParseResult parseResult)
	{
		var include = TreeCommandHandler.SplitCsv(parseResult.GetValue(FindOptions.Include) ?? "path,properties");
		return new FindSnapshotOptions(
			parseResult.GetValue(FindOptions.Type),
			parseResult.GetValue(FindOptions.TypeContains),
			parseResult.GetValue(FindOptions.Name),
			parseResult.GetValue(FindOptions.AutomationId),
			parseResult.GetValue(FindOptions.Text),
			ParsePropertyFilters(parseResult.GetValue(FindOptions.PropertyEquals)),
			ParsePropertyFilters(parseResult.GetValue(FindOptions.PropertyContains)),
			ParsePropertyFilters(parseResult.GetValue(FindOptions.PropertyRegex)),
			parseResult.GetValue(FindOptions.Visible),
			parseResult.GetValue(FindOptions.Enabled),
			parseResult.GetValue(FindOptions.CaseSensitive),
			parseResult.GetValue(FindOptions.Limit),
			include.Contains("path", StringComparer.OrdinalIgnoreCase),
			include.Contains("properties", StringComparer.OrdinalIgnoreCase),
			include.Contains("children", StringComparer.OrdinalIgnoreCase),
			include.Contains("ancestors", StringComparer.OrdinalIgnoreCase));
	}

	private FindCommandOptions CreateCommandOptions(
		TargetSelector selector,
		CliAttachOptions attachOptions,
		FindSnapshotOptions findOptions,
		ParseResult parseResult)
	{
		return new FindCommandOptions(
			selector,
			attachOptions.TimeoutMs,
			attachOptions.AllowInject,
			attachOptions.PipeId,
			findOptions.Type,
			findOptions.TypeContains,
			findOptions.Name,
			findOptions.AutomationId,
			findOptions.Text,
			parseResult.GetValue(FindOptions.PropertyEquals),
			parseResult.GetValue(FindOptions.PropertyContains),
			parseResult.GetValue(FindOptions.PropertyRegex),
			findOptions.RequireVisible,
			findOptions.RequireEnabled,
			findOptions.CaseSensitive,
			findOptions.Limit,
			findOptions.IncludePath,
			findOptions.IncludeProperties,
			findOptions.IncludeChildren,
			findOptions.IncludeAncestors,
			parseResult.GetValue(FindOptions.RequireMatch));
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

	internal static IReadOnlyDictionary<string, string> ParsePropertyFilters(string? value)
	{
		var result = new Dictionary<string, string>(StringComparer.Ordinal);
		if (string.IsNullOrWhiteSpace(value))
			return result;

		foreach (var segment in value.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()))
		{
			var separatorIndex = segment.IndexOf('=');
			if (separatorIndex <= 0 || separatorIndex == segment.Length - 1)
				throw new ArgumentException($"Invalid property filter `{segment}`. Use Name=Value.");

			result[segment.Substring(0, separatorIndex).Trim()] = segment.Substring(separatorIndex + 1).Trim();
		}

		return result;
	}

	private CliFindOptions FindOptions { get; }
	private TargetResolver TargetResolver { get; }
	private ICliAppSessionFactory SessionFactory { get; }
	private TreeSnapshotService TreeSnapshotService { get; }
	private FindSnapshotService FindSnapshotService { get; }
}

public sealed record FindCommandOptions(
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
	int Limit,
	bool IncludePath,
	bool IncludeProperties,
	bool IncludeChildren,
	bool IncludeAncestors,
	bool RequireMatch);
