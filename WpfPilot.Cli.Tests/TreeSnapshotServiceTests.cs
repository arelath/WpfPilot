namespace WpfPilot.Cli.Tests;

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using WpfPilot.Cli.Services;
using WpfPilot.Interop;

[TestFixture]
public sealed class TreeSnapshotServiceTests
{
	[Test]
	public void ShapeFlatComputesDepthIndexPathAndFiltersHiddenNodes()
	{
		var result = new TreeSnapshotService().Shape(CreateSnapshot(), new TreeSnapshotOptions("flat", -1, 100, IncludeHidden: false));

		Assert.AreEqual("flat", result.Shape);
		Assert.AreEqual(3, result.NodeCount);
		Assert.AreEqual(2, result.ReturnedCount);
		Assert.False(result.Truncated);
		Assert.AreEqual(new[] { "root" }, result.RootIds);
		Assert.AreEqual("root", result.Nodes[0].TargetId);
		Assert.AreEqual(0, result.Nodes[0].Depth);
		Assert.AreEqual("/Window[0]", result.Nodes[0].Path);
		Assert.AreEqual(new[] { "save" }, result.Nodes[0].ChildIds);
		Assert.AreEqual(1, result.Nodes[1].Depth);
		Assert.AreEqual(0, result.Nodes[1].Index);
		Assert.AreEqual("/Window[0]/Button[0]", result.Nodes[1].Path);
	}

	[Test]
	public void ShapeNestedIncludesChildrenWhenRequested()
	{
		var result = new TreeSnapshotService().Shape(CreateSnapshot(), new TreeSnapshotOptions("nested", -1, 100, IncludeHidden: true));

		Assert.AreEqual("nested", result.Shape);
		Assert.IsEmpty(result.Nodes);
		Assert.AreEqual(1, result.Roots.Count);
		Assert.AreEqual(new[] { "save", "hidden" }, result.Roots[0].ChildIds);
		Assert.AreEqual(2, result.Roots[0].Children.Count);
		Assert.AreEqual("hidden", result.Roots[0].Children[1].TargetId);
	}

	[Test]
	public void ShapeAppliesMaxDepthAndLimit()
	{
		var maxDepthResult = new TreeSnapshotService().Shape(CreateSnapshot(), new TreeSnapshotOptions("flat", 0, 100, IncludeHidden: true));
		var limitedResult = new TreeSnapshotService().Shape(CreateSnapshot(), new TreeSnapshotOptions("flat", -1, 1, IncludeHidden: true));

		Assert.AreEqual(1, maxDepthResult.ReturnedCount);
		Assert.AreEqual("root", maxDepthResult.Nodes[0].TargetId);
		Assert.True(limitedResult.Truncated);
		Assert.AreEqual(1, limitedResult.ReturnedCount);
	}

	[Test]
	public void ShapeCanFilterByTypeNames()
	{
		var result = new TreeSnapshotService().Shape(
			CreateSnapshot(),
			new TreeSnapshotOptions("flat", -1, 100, IncludeHidden: true, TypeNames: new[] { "Button", "TextBlock" }));

		Assert.AreEqual(2, result.ReturnedCount);
		Assert.AreEqual(new[] { "save", "hidden" }, ToIds(result.Nodes));
		Assert.AreEqual(new[] { "save", "hidden" }, result.RootIds);
		CollectionAssert.AllItemsAreInstancesOfType(result.Nodes, typeof(TreeNodeResult));
		Assert.True(result.Nodes.All(x => x.TypeName is "Button" or "TextBlock"));
	}

	[Test]
	public void ShapeNestedPreservesFilteredDescendantRelationships()
	{
		var result = new TreeSnapshotService().Shape(
			CreateNestedFilterSnapshot(),
			new TreeSnapshotOptions("nested", -1, 100, IncludeHidden: true, TypeNames: new[] { "MenuItem", "Button" }));

		Assert.AreEqual(new[] { "file", "save" }, result.RootIds);
		Assert.AreEqual("file", result.Roots[0].TargetId);
		Assert.AreEqual("open", result.Roots[0].Children[0].TargetId);
		Assert.AreEqual("file", result.Roots[0].Children[0].ParentId);
		Assert.AreEqual("save", result.Roots[1].TargetId);
	}

	[Test]
	public void ShapeFlatProjectsParentsThroughFilteredIntermediates()
	{
		var result = new TreeSnapshotService().Shape(
			CreateNestedFilterSnapshot(),
			new TreeSnapshotOptions("flat", -1, 100, IncludeHidden: true, TypeNames: new[] { "MenuItem", "Button" }));

		var file = result.Nodes.Single(x => x.TargetId == "file");
		var open = result.Nodes.Single(x => x.TargetId == "open");

		Assert.AreEqual(new[] { "file", "save" }, result.RootIds);
		Assert.AreEqual(new[] { "open" }, file.ChildIds);
		Assert.AreEqual("file", open.ParentId);
	}

	[Test]
	public void ShapeCanRootAtTargetSuppressPathsAndFilterOutputProperties()
	{
		var result = new TreeSnapshotService().Shape(
			CreateSnapshot(),
			new TreeSnapshotOptions(
				"flat",
				1,
				100,
				IncludeHidden: true,
				RootTargetId: "save",
				IncludePath: false,
				OutputProperties: new[] { "Name" }));

		Assert.AreEqual(new[] { "save" }, result.RootIds);
		Assert.AreEqual(1, result.ReturnedCount);
		Assert.AreEqual(0, result.Nodes[0].Depth);
		Assert.AreEqual(string.Empty, result.Nodes[0].Path);
		Assert.AreEqual(new[] { "Name" }, new List<string>(result.Nodes[0].Properties.Keys));
	}

	[Test]
	public void ShapeNormalizesNonScalarPropertyValues()
	{
		var snapshot = CreateSnapshot();
		snapshot.Nodes[0].Properties["Complex"] = new object();

		var result = new TreeSnapshotService().Shape(snapshot, new TreeSnapshotOptions("flat", -1, 100, IncludeHidden: true));

		Assert.IsInstanceOf<string>(result.Nodes[0].Properties["Complex"]);
	}

	private static VisualTreeSnapshot CreateSnapshot()
	{
		return new VisualTreeSnapshot(
			new[] { "root" },
			new[]
			{
				new VisualTreeNodeDto(
					"root",
					"Window",
					null,
					new[] { "save", "hidden" },
					new Dictionary<string, object?>
					{
						["Name"] = "Main",
						["IsVisible"] = true,
					}),
				new VisualTreeNodeDto(
					"save",
					"Button",
					"root",
					new string[0],
					new Dictionary<string, object?>
					{
						["Name"] = "Save",
						["IsVisible"] = true,
					}),
				new VisualTreeNodeDto(
					"hidden",
					"TextBlock",
					"root",
					new string[0],
					new Dictionary<string, object?>
					{
						["Name"] = "Hidden",
						["IsVisible"] = false,
					}),
			},
			new[] { "Name", "IsVisible" },
			new Dictionary<string, object?>());
	}

	private static VisualTreeSnapshot CreateNestedFilterSnapshot()
	{
		return new VisualTreeSnapshot(
			new[] { "root" },
			new[]
			{
				new VisualTreeNodeDto(
					"root",
					"Window",
					null,
					new[] { "menu", "panel" },
					new Dictionary<string, object?> { ["IsVisible"] = true }),
				new VisualTreeNodeDto(
					"menu",
					"Menu",
					"root",
					new[] { "file" },
					new Dictionary<string, object?> { ["IsVisible"] = true }),
				new VisualTreeNodeDto(
					"file",
					"MenuItem",
					"menu",
					new[] { "filePresenter" },
					new Dictionary<string, object?> { ["IsVisible"] = true }),
				new VisualTreeNodeDto(
					"filePresenter",
					"ContentPresenter",
					"file",
					new[] { "open" },
					new Dictionary<string, object?> { ["IsVisible"] = true }),
				new VisualTreeNodeDto(
					"open",
					"MenuItem",
					"filePresenter",
					Array.Empty<string>(),
					new Dictionary<string, object?> { ["IsVisible"] = true }),
				new VisualTreeNodeDto(
					"panel",
					"StackPanel",
					"root",
					new[] { "save" },
					new Dictionary<string, object?> { ["IsVisible"] = true }),
				new VisualTreeNodeDto(
					"save",
					"Button",
					"panel",
					Array.Empty<string>(),
					new Dictionary<string, object?> { ["IsVisible"] = true }),
			},
			new[] { "IsVisible" },
			new Dictionary<string, object?>());
	}

	private static IReadOnlyList<string> ToIds(IEnumerable<TreeNodeResult> nodes)
	{
		return nodes.Select(x => x.TargetId).ToArray();
	}
}
