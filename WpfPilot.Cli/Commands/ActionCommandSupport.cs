namespace WpfPilot.Cli.Commands;

using System;
using System.Collections.Generic;
using System.CommandLine;
using System.Linq;
using WpfPilot.AppDriverPayload.Commands;
using WpfPilot.Cli.Connection;
using WpfPilot.Cli.Services;
using WpfPilot.Cli.Targeting;
using WpfPilot.Interop;

internal sealed class ActionCommandSupport
{
	public ActionCommandSupport(
		TreeSnapshotService? treeSnapshotService = null,
		NodeSnapshotService? nodeSnapshotService = null,
		ElementResolver? elementResolver = null)
	{
		TreeSnapshotService = treeSnapshotService ?? new TreeSnapshotService();
		NodeSnapshotService = nodeSnapshotService ?? new NodeSnapshotService();
		ElementResolver = elementResolver ?? new ElementResolver();
	}

	public TreeNodeResult ResolveRequiredTarget(ICliAppSession session, int timeoutMs, ParseResult parseResult, CliElementSelectorOptions selectorOptions, bool useShortIds)
	{
		return ElementResolver.Resolve(FetchTree(session, timeoutMs, GetPropertyNames(parseResult, selectorOptions)), CreateSelector(parseResult, selectorOptions), useShortIds);
	}

	public TreeNodeResult? ResolveOptionalTarget(ICliAppSession session, int timeoutMs, ParseResult parseResult, CliElementSelectorOptions selectorOptions, bool useShortIds)
	{
		var selector = CreateSelector(parseResult, selectorOptions);
		if (!HasAnySelector(selector))
			return null;

		return ElementResolver.Resolve(FetchTree(session, timeoutMs, GetPropertyNames(parseResult, selectorOptions)), selector, useShortIds);
	}

	public object? CreateAfterSnapshot(ICliAppSession session, int timeoutMs, string after, string? targetId)
	{
		if (string.Equals(after, "none", StringComparison.OrdinalIgnoreCase))
			return null;

		var tree = FetchTree(session, timeoutMs, NodeCommandHandler.GetNodePropertyNames());
		if (string.Equals(after, "tree", StringComparison.OrdinalIgnoreCase))
			return tree;

		if (string.Equals(after, "target", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(targetId))
			return NodeSnapshotService.GetNode(tree, new NodeSnapshotOptions(targetId, IncludeAncestors: false, IncludeChildren: false, IncludeSubtree: false));

		return null;
	}

	public ElementSelector CreateSelector(ParseResult parseResult, CliElementSelectorOptions options)
	{
		return new ElementSelector(
			parseResult.GetValue(options.TargetId),
			parseResult.GetValue(options.Type),
			parseResult.GetValue(options.TypeContains),
			parseResult.GetValue(options.Name),
			parseResult.GetValue(options.AutomationId),
			parseResult.GetValue(options.Text),
			FindCommandHandler.ParsePropertyFilters(parseResult.GetValue(options.PropertyEquals)),
			FindCommandHandler.ParsePropertyFilters(parseResult.GetValue(options.PropertyContains)),
			FindCommandHandler.ParsePropertyFilters(parseResult.GetValue(options.PropertyRegex)),
			parseResult.GetValue(options.CaseSensitive),
			parseResult.GetValue(options.First),
			parseResult.GetValue(options.Index),
			parseResult.GetValue(options.RequireVisible),
			parseResult.GetValue(options.RequireEnabled));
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

	private static IReadOnlyList<string> GetPropertyNames(ParseResult parseResult, CliElementSelectorOptions options)
	{
		var propertyNames = new HashSet<string>(NodeCommandHandler.GetNodePropertyNames(), StringComparer.Ordinal)
		{
			"IsVisible",
			"IsEnabled",
		};

		AddFilterPropertyNames(propertyNames, parseResult.GetValue(options.PropertyEquals));
		AddFilterPropertyNames(propertyNames, parseResult.GetValue(options.PropertyContains));
		AddFilterPropertyNames(propertyNames, parseResult.GetValue(options.PropertyRegex));

		return propertyNames.ToArray();
	}

	private static void AddFilterPropertyNames(HashSet<string> propertyNames, string? filterValue)
	{
		foreach (var propertyName in FindCommandHandler.ParsePropertyFilters(filterValue).Keys)
			propertyNames.Add(propertyName);
	}

	private static bool HasAnySelector(ElementSelector selector)
	{
		return !string.IsNullOrWhiteSpace(selector.TargetId) ||
			!string.IsNullOrWhiteSpace(selector.Type) ||
			!string.IsNullOrWhiteSpace(selector.TypeContains) ||
			!string.IsNullOrWhiteSpace(selector.Name) ||
			!string.IsNullOrWhiteSpace(selector.AutomationId) ||
			!string.IsNullOrWhiteSpace(selector.Text) ||
			selector.PropertyEquals?.Count > 0 ||
			selector.PropertyContains?.Count > 0 ||
			selector.PropertyRegex?.Count > 0 ||
			selector.RequireVisible ||
			selector.RequireEnabled;
	}

	private TreeSnapshotService TreeSnapshotService { get; }
	private NodeSnapshotService NodeSnapshotService { get; }
	private ElementResolver ElementResolver { get; }
}
