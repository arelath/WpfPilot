namespace WpfPilot.Cli.Services;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using WpfPilot.Interop;

public sealed class TreeSnapshotService
{
	public TreeSnapshotResult Shape(VisualTreeSnapshot snapshot, TreeSnapshotOptions options)
	{
		_ = snapshot ?? throw new ArgumentNullException(nameof(snapshot));
		_ = options ?? throw new ArgumentNullException(nameof(options));

		var allNodes = snapshot.Nodes
			.Select((node, index) => new WorkingNode(node, index))
			.ToDictionary(x => x.Node.TargetId, StringComparer.Ordinal);

		foreach (var workingNode in allNodes.Values)
		{
			workingNode.Depth = GetDepth(workingNode.Node, allNodes);
			workingNode.Path = BuildPath(workingNode.Node, allNodes);
			workingNode.VisibleIndex = GetVisibleIndex(workingNode.Node, allNodes);
		}

		var filtered = allNodes.Values
			.Where(x => options.IncludeHidden || IsVisible(x.Node))
			.Where(x => options.MaxDepth < 0 || x.Depth <= options.MaxDepth)
			.OrderBy(x => x.SourceIndex)
			.ToArray();
		var truncated = filtered.Length > options.Limit;
		var limited = filtered.Take(Math.Max(0, options.Limit)).ToArray();
		var includedIds = new HashSet<string>(limited.Select(x => x.Node.TargetId), StringComparer.Ordinal);
		var flatNodes = limited
			.Select(x => ToResultNode(x, includedIds, includeChildren: false))
			.ToArray();

		if (string.Equals(options.Shape, "nested", StringComparison.OrdinalIgnoreCase))
		{
			var nestedRoots = limited
				.Where(x => x.Node.ParentId is null || !includedIds.Contains(x.Node.ParentId))
				.Select(x => ToResultNode(x, includedIds, includeChildren: true, allNodes))
				.ToArray();

			return new TreeSnapshotResult(
				"nested",
				nestedRoots.Select(x => x.TargetId).ToArray(),
				snapshot.Nodes.Count,
				flatNodes.Length,
				truncated,
				Array.Empty<TreeNodeResult>(),
				nestedRoots,
				snapshot.RequestedProperties);
		}

		return new TreeSnapshotResult(
			"flat",
			flatNodes.Where(x => x.ParentId is null || !includedIds.Contains(x.ParentId)).Select(x => x.TargetId).ToArray(),
			snapshot.Nodes.Count,
			flatNodes.Length,
			truncated,
			flatNodes,
			Array.Empty<TreeNodeResult>(),
			snapshot.RequestedProperties);
	}

	private static TreeNodeResult ToResultNode(
		WorkingNode workingNode,
		HashSet<string> includedIds,
		bool includeChildren,
		Dictionary<string, WorkingNode>? allNodes = null)
	{
		var childIds = workingNode.Node.ChildIds.Where(includedIds.Contains).ToArray();
		var children = Array.Empty<TreeNodeResult>();
		if (includeChildren && allNodes is not null)
		{
			children = childIds
				.Select(x => ToResultNode(allNodes[x], includedIds, includeChildren: true, allNodes))
				.ToArray();
		}

		return new TreeNodeResult(
			workingNode.Node.TargetId,
			workingNode.Node.TypeName,
			workingNode.Node.ParentId,
			childIds,
			workingNode.Depth,
			workingNode.VisibleIndex,
			workingNode.Path,
			NormalizeProperties(workingNode.Node.Properties),
			children);
	}

	private static int GetDepth(VisualTreeNodeDto node, Dictionary<string, WorkingNode> allNodes)
	{
		var depth = 0;
		var current = node;
		while (current.ParentId is not null && allNodes.TryGetValue(current.ParentId, out var parent))
		{
			depth++;
			current = parent.Node;
		}

		return depth;
	}

	private static int GetVisibleIndex(VisualTreeNodeDto node, Dictionary<string, WorkingNode> allNodes)
	{
		if (node.ParentId is null || !allNodes.TryGetValue(node.ParentId, out var parent))
			return 0;

		return parent.Node.ChildIds.IndexOf(node.TargetId);
	}

	private static string BuildPath(VisualTreeNodeDto node, Dictionary<string, WorkingNode> allNodes)
	{
		var segments = new Stack<string>();
		var current = node;
		while (true)
		{
			segments.Push($"{current.TypeName}[{GetVisibleIndex(current, allNodes).ToString(CultureInfo.InvariantCulture)}]");
			if (current.ParentId is null || !allNodes.TryGetValue(current.ParentId, out var parent))
				break;

			current = parent.Node;
		}

		return "/" + string.Join("/", segments);
	}

	private static bool IsVisible(VisualTreeNodeDto node)
	{
		return !node.Properties.TryGetValue("IsVisible", out var isVisible) ||
			isVisible is not bool visible ||
			visible;
	}

	private static Dictionary<string, object?> NormalizeProperties(Dictionary<string, object?> properties)
	{
		return properties.ToDictionary(x => x.Key, x => NormalizePropertyValue(x.Value), StringComparer.Ordinal);
	}

	private static object? NormalizePropertyValue(object? value)
	{
		if (value is null ||
			value is string ||
			value is bool ||
			value is char ||
			value is byte ||
			value is sbyte ||
			value is short ||
			value is ushort ||
			value is int ||
			value is uint ||
			value is long ||
			value is ulong ||
			value is float ||
			value is double ||
			value is decimal ||
			value is DateTime ||
			value is DateTimeOffset ||
			value is Guid)
		{
			return value;
		}

		return value.ToString();
	}

	private sealed class WorkingNode
	{
		public WorkingNode(VisualTreeNodeDto node, int sourceIndex)
		{
			Node = node;
			SourceIndex = sourceIndex;
		}

		public VisualTreeNodeDto Node { get; }
		public int SourceIndex { get; }
		public int Depth { get; set; }
		public int VisibleIndex { get; set; }
		public string Path { get; set; } = string.Empty;
	}
}

public sealed record TreeSnapshotOptions(string Shape, int MaxDepth, int Limit, bool IncludeHidden);

public sealed record TreeSnapshotResult(
	string Shape,
	IReadOnlyList<string> RootIds,
	int NodeCount,
	int ReturnedCount,
	bool Truncated,
	IReadOnlyList<TreeNodeResult> Nodes,
	IReadOnlyList<TreeNodeResult> Roots,
	IReadOnlyList<string> RequestedProperties);

public sealed record TreeNodeResult(
	string TargetId,
	string TypeName,
	string? ParentId,
	IReadOnlyList<string> ChildIds,
	int Depth,
	int Index,
	string Path,
	IReadOnlyDictionary<string, object?> Properties,
	IReadOnlyList<TreeNodeResult> Children);
