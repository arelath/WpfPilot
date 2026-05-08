namespace WpfPilot.Cli.Tests;

using System.Collections.Generic;
using NUnit.Framework;
using WpfPilot.Cli.Services;

[TestFixture]
public sealed class NodeSnapshotServiceTests
{
	[Test]
	public void GetNodeReturnsAncestorsChildrenAndSubtree()
	{
		var result = new NodeSnapshotService().GetNode(
			CreateTree(),
			new NodeSnapshotOptions("panel", IncludeAncestors: true, IncludeChildren: true, IncludeSubtree: true));

		Assert.IsNotNull(result);
		Assert.AreEqual("panel", result!.Node.TargetId);
		Assert.AreEqual(new[] { "root" }, ToIds(result.Ancestors));
		Assert.AreEqual(new[] { "save" }, ToIds(result.Children));
		Assert.AreEqual(new[] { "save" }, ToIds(result.Subtree));
	}

	[Test]
	public void GetNodeReturnsNullForMissingTargetId()
	{
		Assert.IsNull(new NodeSnapshotService().GetNode(CreateTree(), new NodeSnapshotOptions("missing", false, false, false)));
	}

	[Test]
	public void GetNodeLimitsSubtreeDepth()
	{
		var result = new NodeSnapshotService().GetNode(
			CreateTree(),
			new NodeSnapshotOptions("root", IncludeAncestors: false, IncludeChildren: false, IncludeSubtree: true, SubtreeDepth: 1));

		Assert.IsNotNull(result);
		Assert.AreEqual(new[] { "panel" }, ToIds(result!.Subtree));
	}

	private static IReadOnlyList<string> ToIds(IEnumerable<TreeNodeResult> nodes)
	{
		var ids = new List<string>();
		foreach (var node in nodes)
			ids.Add(node.TargetId);

		return ids;
	}

	private static TreeSnapshotResult CreateTree()
	{
		var nodes = new[]
		{
			new TreeNodeResult("root", "Window", null, new[] { "panel" }, 0, 0, "/Window[0]", new Dictionary<string, object?>(), new TreeNodeResult[0]),
			new TreeNodeResult("panel", "StackPanel", "root", new[] { "save" }, 1, 0, "/Window[0]/StackPanel[0]", new Dictionary<string, object?>(), new TreeNodeResult[0]),
			new TreeNodeResult("save", "Button", "panel", new string[0], 2, 0, "/Window[0]/StackPanel[0]/Button[0]", new Dictionary<string, object?>(), new TreeNodeResult[0]),
		};

		return new TreeSnapshotResult("flat", new[] { "root" }, nodes.Length, nodes.Length, false, nodes, new TreeNodeResult[0], new string[0]);
	}
}
