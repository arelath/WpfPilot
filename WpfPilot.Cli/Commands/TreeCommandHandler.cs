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

public sealed class TreeCommandHandler : CommandHandlerBase
{
	public static readonly IReadOnlyList<string> DefaultPropertyNames = new[]
	{
		"Name",
		"AutomationProperties.Name",
		"AutomationProperties.AutomationId",
		"Text",
		"Content",
		"IsVisible",
		"IsEnabled",
	};

	public TreeCommandHandler(
		CliCommonOptions commonOptions,
		CliTreeOptions treeOptions,
		TargetResolver? targetResolver = null,
		ICliAppSessionFactory? sessionFactory = null,
		TreeSnapshotService? treeSnapshotService = null,
		TextWriter? output = null,
		TextWriter? error = null,
		CliResponseFactory? responseFactory = null)
		: base(commonOptions, output, error, responseFactory)
	{
		TreeOptions = treeOptions ?? throw new ArgumentNullException(nameof(treeOptions));
		TargetResolver = targetResolver ?? new TargetResolver();
		SessionFactory = sessionFactory ?? new CliAppSessionFactory();
		TreeSnapshotService = treeSnapshotService ?? new TreeSnapshotService();
	}

	public override int Invoke(ParseResult parseResult)
	{
		var selector = GetTargetSelector(parseResult);
		var attachOptions = CliAttachOptions.FromParseResult(parseResult, CommonOptions);
		var propertySelection = GetPropertySelection(parseResult.GetValue(TreeOptions.Properties));
		var propertyNames = GetRequestedPropertyNames(propertySelection, includeHidden: parseResult.GetValue(TreeOptions.IncludeHidden));
		var treeOptions = CreateTreeOptions(parseResult, propertySelection.OutputProperties);
		var commandOptions = new TreeCommandOptions(
			selector,
			attachOptions.TimeoutMs,
			attachOptions.AllowInject,
			attachOptions.PipeId,
			treeOptions.RootTargetId,
			treeOptions.Shape,
			treeOptions.MaxDepth,
			treeOptions.Limit,
			treeOptions.IncludePath,
			treeOptions.IncludeHidden,
			propertySelection.OutputProperties,
			treeOptions.TypeNames);

		try
		{
			using var session = SessionFactory.Attach(selector, attachOptions, TargetResolver);
			var command = CliAppSession.CreateCommand(nameof(GetVisualTreeCommand));
			command["AsSnapshot"] = true;
			command["PropNames"] = propertyNames;
			command["TimeoutMs"] = attachOptions.TimeoutMs;
			object? response = session.Send(command, attachOptions.TimeoutMs);

			if (!VisualTreeResponseReader.TryReadSnapshot(response, propertyNames, out VisualTreeSnapshot snapshot))
				return WriteError(parseResult, "tree", new CliError("protocol-error", "The target returned an unexpected visual tree response.", commandOptions), session.Target);

			if (!string.IsNullOrWhiteSpace(treeOptions.RootTargetId))
			{
				var resolution = TargetIdService.Resolve(snapshot.Nodes.Select(x => x.TargetId), treeOptions.RootTargetId, parseResult.GetValue(CommonOptions.UseShortIds));
				if (resolution.Status == TargetIdResolutionStatus.Ambiguous)
					return WriteError(parseResult, "tree", new CliError("ambiguous-target", $"TargetId `{treeOptions.RootTargetId}` matched more than one element.", resolution.Matches), session.Target);

				if (resolution.TargetId is null)
					return WriteError(parseResult, "tree", new CliError("stale-target", $"TargetId `{treeOptions.RootTargetId}` was not found in the current visual tree.", commandOptions), session.Target);

				treeOptions = treeOptions with { RootTargetId = resolution.TargetId };
			}

			var data = TreeSnapshotService.Shape(snapshot, treeOptions);
			return WriteSuccess(parseResult, "tree", session.Target, data);
		}
		catch (TargetResolutionException ex)
		{
			return WriteError(parseResult, "tree", new CliError(ex.Code, ex.Message, commandOptions));
		}
		catch (CliAppSessionException ex)
		{
			return WriteError(parseResult, "tree", new CliError(ex.Code, ex.Message, commandOptions));
		}
		catch (TimeoutException ex)
		{
			return WriteError(parseResult, "tree", new CliError("command-timeout", ex.Message, commandOptions));
		}
		catch (InvalidOperationException ex) when (ex.Message.StartsWith("App has exited.", StringComparison.Ordinal))
		{
			return WriteError(parseResult, "tree", new CliError("target-exited", ex.Message, commandOptions));
		}
	}

	private TreeSnapshotOptions CreateTreeOptions(ParseResult parseResult, IReadOnlyList<string> outputProperties)
	{
		return new TreeSnapshotOptions(
			parseResult.GetValue(TreeOptions.Shape) ?? "flat",
			parseResult.GetValue(TreeOptions.MaxDepth),
			parseResult.GetValue(TreeOptions.Limit),
			parseResult.GetValue(TreeOptions.IncludeHidden),
			parseResult.GetValue(TreeOptions.Root),
			parseResult.GetValue(TreeOptions.IncludePath),
			outputProperties,
			GetTypeNameSelection(parseResult.GetValue(TreeOptions.TypeNames)));
	}

	internal static PropertySelection GetPropertySelection(string? rawProperties)
	{
		var value = rawProperties ?? string.Join(",", DefaultPropertyNames);
		if (string.Equals(value, "default", StringComparison.OrdinalIgnoreCase))
			return new PropertySelection(DefaultPropertyNames);
		if (string.Equals(value, "none", StringComparison.OrdinalIgnoreCase))
			return new PropertySelection(Array.Empty<string>());

		return new PropertySelection(SplitCsv(value));
	}

	internal static IReadOnlyList<string> SplitCsv(string value)
	{
		return value
			.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
			.Select(x => x.Trim())
			.Where(x => x.Length != 0)
			.Distinct(StringComparer.Ordinal)
			.ToArray();
	}

	internal static IReadOnlyList<string> GetTypeNameSelection(string? rawTypeNames)
	{
		if (string.IsNullOrWhiteSpace(rawTypeNames))
			return Array.Empty<string>();

		return SplitCsv(rawTypeNames);
	}

	private static IReadOnlyList<string> GetRequestedPropertyNames(PropertySelection selection, bool includeHidden)
	{
		var requestedProperties = selection.OutputProperties.ToList();
		if (!includeHidden && !requestedProperties.Contains("IsVisible", StringComparer.Ordinal))
			requestedProperties.Add("IsVisible");

		return requestedProperties
			.Distinct(StringComparer.Ordinal)
			.ToArray();
	}

	private CliTreeOptions TreeOptions { get; }
	private TargetResolver TargetResolver { get; }
	private ICliAppSessionFactory SessionFactory { get; }
	private TreeSnapshotService TreeSnapshotService { get; }
}

public sealed record TreeCommandOptions(
	TargetSelector Target,
	int TimeoutMs,
	bool AllowInject,
	string? PipeId,
	string? RootTargetId,
	string Shape,
	int MaxDepth,
	int Limit,
	bool IncludePath,
	bool IncludeHidden,
	IReadOnlyList<string> Properties,
	IReadOnlyList<string> TypeNames);

public sealed record PropertySelection(IReadOnlyList<string> OutputProperties);
