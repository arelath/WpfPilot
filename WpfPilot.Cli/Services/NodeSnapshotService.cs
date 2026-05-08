namespace WpfPilot.Cli.Services;

using System;
using System.Collections.Generic;
using System.Linq;

public sealed class NodeSnapshotService
{
	public NodeSnapshotResult? GetNode(TreeSnapshotResult snapshot, NodeSnapshotOptions options)
	{
		_ = snapshot ?? throw new ArgumentNullException(nameof(snapshot));
		_ = options ?? throw new ArgumentNullException(nameof(options));

		var nodes = snapshot.Nodes.ToDictionary(x => x.TargetId, StringComparer.Ordinal);
		if (!nodes.TryGetValue(options.TargetId, out var node))
			return null;

		return new NodeSnapshotResult(
			node,
			options.IncludeAncestors ? GetAncestors(node, nodes) : Array.Empty<TreeNodeResult>(),
			options.IncludeChildren ? GetChildren(node, nodes) : Array.Empty<TreeNodeResult>(),
			options.IncludeSubtree ? GetSubtree(node, nodes, options.SubtreeDepth).ToArray() : Array.Empty<TreeNodeResult>());
	}

	private static IReadOnlyList<TreeNodeResult> GetAncestors(TreeNodeResult node, IReadOnlyDictionary<string, TreeNodeResult> nodes)
	{
		var ancestors = new Stack<TreeNodeResult>();
		var current = node;
		while (current.ParentId is not null && nodes.TryGetValue(current.ParentId, out var parent))
		{
			ancestors.Push(parent);
			current = parent;
		}

		return ancestors.ToArray();
	}

	private static IReadOnlyList<TreeNodeResult> GetChildren(TreeNodeResult node, IReadOnlyDictionary<string, TreeNodeResult> nodes)
	{
		return node.ChildIds
			.Where(nodes.ContainsKey)
			.Select(x => nodes[x])
			.ToArray();
	}

	private static IEnumerable<TreeNodeResult> GetSubtree(TreeNodeResult node, IReadOnlyDictionary<string, TreeNodeResult> nodes, int remainingDepth)
	{
		if (remainingDepth <= 0)
			yield break;

		foreach (var child in GetChildren(node, nodes))
		{
			yield return child;

			foreach (var descendant in GetSubtree(child, nodes, remainingDepth - 1))
				yield return descendant;
		}
	}
}

public sealed record NodeSnapshotOptions(
	string TargetId,
	bool IncludeAncestors,
	bool IncludeChildren,
	bool IncludeSubtree,
	int SubtreeDepth = int.MaxValue);

public sealed record NodeSnapshotResult(
	TreeNodeResult Node,
	IReadOnlyList<TreeNodeResult> Ancestors,
	IReadOnlyList<TreeNodeResult> Children,
	IReadOnlyList<TreeNodeResult> Subtree);
