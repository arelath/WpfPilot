namespace WpfPilot.Cli.Services;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

public sealed class FindSnapshotService
{
	public FindSnapshotResult Find(TreeSnapshotResult snapshot, FindSnapshotOptions options)
	{
		_ = snapshot ?? throw new ArgumentNullException(nameof(snapshot));
		_ = options ?? throw new ArgumentNullException(nameof(options));

		var matches = snapshot.Nodes
			.Where(node => Matches(node, options))
			.ToArray();
		var nodes = snapshot.Nodes.ToDictionary(x => x.TargetId, StringComparer.Ordinal);
		var limited = matches.Take(Math.Max(0, options.Limit)).Select(x => ApplyIncludeOptions(x, options, nodes)).ToArray();

		return new FindSnapshotResult(
			limited.Length,
			matches.Length,
			matches.Length > limited.Length,
			limited);
	}

	private static bool Matches(TreeNodeResult node, FindSnapshotOptions options)
	{
		return MatchesOptional(node.TypeName, options.Type, exact: true, options) &&
			MatchesOptional(node.TypeName, options.TypeContains, exact: false, options) &&
			MatchesAnyProperty(node, new[] { "Name", "AutomationProperties.Name" }, options.Name, exact: true, options) &&
			MatchesAnyProperty(node, new[] { "AutomationProperties.AutomationId", "AutomationProperties.Id" }, options.AutomationId, exact: true, options) &&
			MatchesAnyProperty(node, new[] { "Text", "Content" }, options.Text, exact: false, options) &&
			MatchesPropertyFilters(node, options.PropertyEquals, PropertyFilterMode.Equals, options) &&
			MatchesPropertyFilters(node, options.PropertyContains, PropertyFilterMode.Contains, options) &&
			MatchesPropertyFilters(node, options.PropertyRegex, PropertyFilterMode.Regex, options) &&
			MatchesBoolProperty(node, "IsVisible", options.RequireVisible) &&
			MatchesBoolProperty(node, "IsEnabled", options.RequireEnabled);
	}

	private static bool MatchesOptional(string candidate, string? expected, bool exact, FindSnapshotOptions options)
	{
		if (string.IsNullOrEmpty(expected))
			return true;

		return exact ?
			string.Equals(candidate, expected, GetComparison(options)) :
			candidate.IndexOf(expected, GetComparison(options)) >= 0;
	}

	private static bool MatchesAnyProperty(TreeNodeResult node, IReadOnlyList<string> propertyNames, string? expected, bool exact, FindSnapshotOptions options)
	{
		if (string.IsNullOrEmpty(expected))
			return true;

		return propertyNames.Any(propertyName =>
			node.Properties.TryGetValue(propertyName, out var value) &&
			value is not null &&
			MatchesOptional(value.ToString() ?? string.Empty, expected, exact, options));
	}

	private static bool MatchesPropertyFilters(
		TreeNodeResult node,
		IReadOnlyDictionary<string, string> filters,
		PropertyFilterMode mode,
		FindSnapshotOptions options)
	{
		foreach (var filter in filters)
		{
			if (!node.Properties.TryGetValue(filter.Key, out var value) || value is null)
				return false;

			var candidate = value.ToString() ?? string.Empty;
			switch (mode)
			{
				case PropertyFilterMode.Equals:
					if (!string.Equals(candidate, filter.Value, GetComparison(options)))
						return false;
					break;
				case PropertyFilterMode.Contains:
					if (candidate.IndexOf(filter.Value, GetComparison(options)) < 0)
						return false;
					break;
				case PropertyFilterMode.Regex:
					var regexOptions = options.CaseSensitive ? RegexOptions.None : RegexOptions.IgnoreCase;
					if (!Regex.IsMatch(candidate, filter.Value, regexOptions))
						return false;
					break;
			}
		}

		return true;
	}

	private static bool MatchesBoolProperty(TreeNodeResult node, string propertyName, bool required)
	{
		if (!required)
			return true;

		return node.Properties.TryGetValue(propertyName, out var value) && IsTrue(value);
	}

	private static bool IsTrue(object? value)
	{
		if (value is bool boolValue)
			return boolValue;

		return bool.TryParse(value?.ToString(), out var parsed) && parsed;
	}

	private static TreeNodeResult ApplyIncludeOptions(TreeNodeResult node, FindSnapshotOptions options, IReadOnlyDictionary<string, TreeNodeResult> nodes)
	{
		return node with
		{
			Path = options.IncludePath ? node.Path : string.Empty,
			Properties = options.IncludeProperties ? node.Properties : new Dictionary<string, object?>(),
			Children = options.IncludeChildren ? GetChildren(node, nodes) : Array.Empty<TreeNodeResult>(),
			Ancestors = options.IncludeAncestors ? GetAncestors(node, nodes) : null,
		};
	}

	private static IReadOnlyList<TreeNodeResult> GetChildren(TreeNodeResult node, IReadOnlyDictionary<string, TreeNodeResult> nodes)
	{
		return node.ChildIds
			.Where(nodes.ContainsKey)
			.Select(x => nodes[x] with { Children = Array.Empty<TreeNodeResult>(), Ancestors = null })
			.ToArray();
	}

	private static IReadOnlyList<TreeNodeResult> GetAncestors(TreeNodeResult node, IReadOnlyDictionary<string, TreeNodeResult> nodes)
	{
		var ancestors = new Stack<TreeNodeResult>();
		var current = node;
		while (current.ParentId is not null && nodes.TryGetValue(current.ParentId, out var parent))
		{
			ancestors.Push(parent with { Children = Array.Empty<TreeNodeResult>(), Ancestors = null });
			current = parent;
		}

		return ancestors.ToArray();
	}

	private static StringComparison GetComparison(FindSnapshotOptions options)
	{
		return options.CaseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
	}

	private enum PropertyFilterMode
	{
		Equals,
		Contains,
		Regex,
	}
}

public sealed record FindSnapshotOptions(
	string? Type,
	string? TypeContains,
	string? Name,
	string? AutomationId,
	string? Text,
	IReadOnlyDictionary<string, string> PropertyEquals,
	IReadOnlyDictionary<string, string> PropertyContains,
	IReadOnlyDictionary<string, string> PropertyRegex,
	bool RequireVisible,
	bool RequireEnabled,
	bool CaseSensitive,
	int Limit,
	bool IncludePath,
	bool IncludeProperties,
	bool IncludeChildren = false,
	bool IncludeAncestors = false);

public sealed record FindSnapshotResult(
	int Count,
	int TotalMatches,
	bool Truncated,
	IReadOnlyList<TreeNodeResult> Matches);
