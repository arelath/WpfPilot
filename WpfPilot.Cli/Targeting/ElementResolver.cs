namespace WpfPilot.Cli.Targeting;

using System;
using System.Collections.Generic;
using System.Linq;
using WpfPilot.Cli.Services;

public sealed class ElementResolver
{
	public ElementResolver(FindSnapshotService? findSnapshotService = null)
	{
		FindSnapshotService = findSnapshotService ?? new FindSnapshotService();
	}

	public TreeNodeResult Resolve(TreeSnapshotResult snapshot, ElementSelector selector, bool useShortIds = true)
	{
		_ = snapshot ?? throw new ArgumentNullException(nameof(snapshot));
		_ = selector ?? throw new ArgumentNullException(nameof(selector));

		if (!string.IsNullOrWhiteSpace(selector.TargetId))
			return ResolveTargetId(snapshot, selector.TargetId, useShortIds);

		var findOptions = ToFindOptions(selector);
		if (!HasAnyFilter(selector))
			throw new ElementResolutionException("invalid-arguments", "An element selector is required. Use --target-id or a find-style filter.");

		var result = FindSnapshotService.Find(snapshot, findOptions);
		var candidates = result.Matches;
		if (candidates.Count == 0)
			throw new ElementResolutionException("no-match", "No elements matched the selector.", candidates);

		if (selector.Index.HasValue)
		{
			if (selector.Index.Value < 0 || selector.Index.Value >= candidates.Count)
				throw new ElementResolutionException("no-match", $"No element exists at index {selector.Index.Value}.", candidates);

			return candidates[selector.Index.Value];
		}

		if (selector.First)
			return candidates[0];

		if (candidates.Count > 1)
			throw new ElementResolutionException("ambiguous-target", "More than one element matched the selector.", candidates);

		return candidates[0];
	}

	private static TreeNodeResult ResolveTargetId(TreeSnapshotResult snapshot, string targetId, bool useShortIds)
	{
		var resolution = TargetIdService.Resolve(snapshot.Nodes.Select(x => x.TargetId), targetId, useShortIds);
		if (resolution.Status == TargetIdResolutionStatus.Ambiguous)
		{
			throw new ElementResolutionException(
				"ambiguous-target",
				$"TargetId `{targetId}` matched more than one element.",
				snapshot.Nodes.Where(x => resolution.Matches.Contains(x.TargetId, StringComparer.Ordinal)).ToArray());
		}

		if (resolution.TargetId is null)
			throw new ElementResolutionException("stale-target", $"TargetId `{targetId}` was not found in the current visual tree.");

		var node = snapshot.Nodes.First(x => x.TargetId == resolution.TargetId);

		return node;
	}

	private static FindSnapshotOptions ToFindOptions(ElementSelector selector)
	{
		return new FindSnapshotOptions(
			selector.Type,
			selector.TypeContains,
			selector.Name,
			selector.AutomationId,
			selector.Text,
			selector.PropertyEquals ?? new Dictionary<string, string>(),
			selector.PropertyContains ?? new Dictionary<string, string>(),
			selector.PropertyRegex ?? new Dictionary<string, string>(),
			selector.RequireVisible,
			selector.RequireEnabled,
			selector.CaseSensitive,
			int.MaxValue,
			IncludePath: true,
			IncludeProperties: true);
	}

	private static bool HasAnyFilter(ElementSelector selector)
	{
		return !string.IsNullOrWhiteSpace(selector.Type) ||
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

	private FindSnapshotService FindSnapshotService { get; }
}
