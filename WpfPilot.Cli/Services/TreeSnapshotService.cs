namespace WpfPilot.Cli.Services;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Serialization;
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

		WorkingNode? rootNode = null;
		if (!string.IsNullOrWhiteSpace(options.RootTargetId) &&
			!allNodes.TryGetValue(options.RootTargetId, out rootNode))
		{
			return Empty(options, snapshot);
		}

		var rootDepth = rootNode?.Depth ?? 0;
		var outputProperties = options.OutputProperties is null
			? null
			: new HashSet<string>(options.OutputProperties, StringComparer.Ordinal);
		var typeNames = options.TypeNames is null || options.TypeNames.Count == 0
			? null
			: new HashSet<string>(options.TypeNames, StringComparer.Ordinal);
		var filtered = allNodes.Values
			.Where(x => rootNode is null || IsSelfOrDescendant(x.Node, rootNode.Node.TargetId, allNodes))
			.Where(x => options.IncludeHidden || IsVisible(x.Node))
			.Where(x => typeNames is null || typeNames.Contains(x.Node.TypeName))
			.Where(x => options.MaxDepth < 0 || x.Depth - rootDepth <= options.MaxDepth)
			.OrderBy(x => x.SourceIndex)
			.ToArray();
		var truncated = filtered.Length > options.Limit;
		var limited = filtered.Take(Math.Max(0, options.Limit)).ToArray();
		var includedIds = new HashSet<string>(limited.Select(x => x.Node.TargetId), StringComparer.Ordinal);
		var relationships = CreateProjectedRelationships(limited, allNodes, includedIds);
		var flatNodes = limited
			.Select(x => ToResultNode(x, relationships, rootDepth, options.IncludePath, outputProperties, includeChildren: false))
			.ToArray();

		if (string.Equals(options.Shape, "nested", StringComparison.OrdinalIgnoreCase))
		{
			var nestedRoots = limited
				.Where(x => !relationships.ParentIds.TryGetValue(x.Node.TargetId, out var parentId) || parentId is null)
				.Select(x => ToResultNode(x, relationships, rootDepth, options.IncludePath, outputProperties, includeChildren: true, allNodes))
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
			flatNodes.Where(x => x.ParentId is null).Select(x => x.TargetId).ToArray(),
			snapshot.Nodes.Count,
			flatNodes.Length,
			truncated,
			flatNodes,
			Array.Empty<TreeNodeResult>(),
			snapshot.RequestedProperties);
	}

	private static TreeNodeResult ToResultNode(
		WorkingNode workingNode,
		ProjectedRelationships relationships,
		int rootDepth,
		bool includePath,
		HashSet<string>? outputProperties,
		bool includeChildren,
		Dictionary<string, WorkingNode>? allNodes = null)
	{
		var parentId = relationships.ParentIds.TryGetValue(workingNode.Node.TargetId, out var projectedParentId)
			? projectedParentId
			: null;
		var childIds = relationships.ChildIds.TryGetValue(workingNode.Node.TargetId, out var projectedChildIds)
			? projectedChildIds
			: Array.Empty<string>();
		var children = Array.Empty<TreeNodeResult>();
		if (includeChildren && allNodes is not null)
		{
			children = childIds
				.Select(x => ToResultNode(allNodes[x], relationships, rootDepth, includePath, outputProperties, includeChildren: true, allNodes))
				.ToArray();
		}

		return new TreeNodeResult(
			workingNode.Node.TargetId,
			workingNode.Node.TypeName,
			parentId,
			childIds,
			Math.Max(0, workingNode.Depth - rootDepth),
			workingNode.VisibleIndex,
			includePath ? workingNode.Path : string.Empty,
			NormalizeProperties(workingNode.Node.Properties, outputProperties),
			children);
	}

	private static ProjectedRelationships CreateProjectedRelationships(
		IReadOnlyList<WorkingNode> includedNodes,
		Dictionary<string, WorkingNode> allNodes,
		HashSet<string> includedIds)
	{
		var parentIds = new Dictionary<string, string?>(StringComparer.Ordinal);
		var childIds = includedNodes.ToDictionary(
			x => x.Node.TargetId,
			_ => new List<string>(),
			StringComparer.Ordinal);

		foreach (var includedNode in includedNodes)
		{
			var parentId = FindNearestIncludedParentId(includedNode.Node, allNodes, includedIds);
			parentIds[includedNode.Node.TargetId] = parentId;
			if (parentId is not null && childIds.TryGetValue(parentId, out var children))
				children.Add(includedNode.Node.TargetId);
		}

		return new ProjectedRelationships(
			parentIds,
			childIds.ToDictionary(
				x => x.Key,
				x => (IReadOnlyList<string>) x.Value.ToArray(),
				StringComparer.Ordinal));
	}

	private static string? FindNearestIncludedParentId(
		VisualTreeNodeDto node,
		Dictionary<string, WorkingNode> allNodes,
		HashSet<string> includedIds)
	{
		var parentId = node.ParentId;
		while (parentId is not null && allNodes.TryGetValue(parentId, out var parent))
		{
			if (includedIds.Contains(parentId))
				return parentId;

			parentId = parent.Node.ParentId;
		}

		return null;
	}

	private static TreeSnapshotResult Empty(TreeSnapshotOptions options, VisualTreeSnapshot snapshot)
	{
		return new TreeSnapshotResult(
			options.Shape,
			Array.Empty<string>(),
			snapshot.Nodes.Count,
			0,
			false,
			Array.Empty<TreeNodeResult>(),
			Array.Empty<TreeNodeResult>(),
			snapshot.RequestedProperties);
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

	private static bool IsSelfOrDescendant(VisualTreeNodeDto node, string rootTargetId, Dictionary<string, WorkingNode> allNodes)
	{
		var current = node;
		while (true)
		{
			if (string.Equals(current.TargetId, rootTargetId, StringComparison.Ordinal))
				return true;

			if (current.ParentId is null || !allNodes.TryGetValue(current.ParentId, out var parent))
				return false;

			current = parent.Node;
		}
	}

	private static bool IsVisible(VisualTreeNodeDto node)
	{
		return !node.Properties.TryGetValue("IsVisible", out var isVisible) ||
			isVisible is not bool visible ||
			visible;
	}

	private static Dictionary<string, object?> NormalizeProperties(Dictionary<string, object?> properties, HashSet<string>? outputProperties)
	{
		var selectedProperties = outputProperties is null
			? properties
			: properties.Where(x => outputProperties.Contains(x.Key));

		return selectedProperties.ToDictionary(x => x.Key, x => NormalizePropertyValue(x.Value), StringComparer.Ordinal);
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

	private sealed record ProjectedRelationships(
		IReadOnlyDictionary<string, string?> ParentIds,
		IReadOnlyDictionary<string, IReadOnlyList<string>> ChildIds);
}

public sealed record TreeSnapshotOptions(
	string Shape,
	int MaxDepth,
	int Limit,
	bool IncludeHidden,
	string? RootTargetId = null,
	bool IncludePath = true,
	IReadOnlyList<string>? OutputProperties = null,
	IReadOnlyList<string>? TypeNames = null);

public sealed record TreeSnapshotResult(
	string Shape,
	[property: JsonIgnore]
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
	[property: JsonIgnore]
	int Depth,
	[property: JsonIgnore]
	int Index,
	string Path,
	IReadOnlyDictionary<string, object?> Properties,
	IReadOnlyList<TreeNodeResult> Children,
	IReadOnlyList<TreeNodeResult>? Ancestors = null);
