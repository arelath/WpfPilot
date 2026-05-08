namespace WpfPilot.Tests;

using System;
using System.Collections.Generic;
using NUnit.Framework;
using WpfPilot.AppDriverPayload.Commands;
using WpfPilot.Interop;
using WpfPilot.Utility.WpfUtility.Tree;
using Command = WpfPilot.Interop.NamedPipeServer.Command;

[TestFixture]
public sealed class VisualTreeSnapshotTests
{
	[Test]
	public void FromNodesBuildsRootIdsLinksPropertiesAndMetadata()
	{
		var rootId = Guid.NewGuid();
		var childId = Guid.NewGuid();
		var nodes = new List<Dictionary<string, object?>>
		{
			new()
			{
				["TargetId"] = rootId,
				["TypeName"] = "Window",
				["ParentId"] = null,
				["ChildIds"] = new[] { childId.ToString() },
				["Properties"] = new Dictionary<string, object?>
				{
					["Name"] = WrappedArg<object>.Wrap("MainWindow"),
					["IsVisible"] = WrappedArg<object>.Wrap(true),
				},
			},
			new()
			{
				["TargetId"] = childId,
				["TypeName"] = "Button",
				["ParentId"] = rootId,
				["ChildIds"] = new string[0],
				["Properties"] = new Dictionary<string, object?>
				{
					["Content"] = WrappedArg<object>.Wrap("Save"),
				},
			},
		};

		var snapshot = VisualTreeSnapshot.FromNodes(nodes, new[] { "IsVisible", "Name" });

		Assert.AreEqual(new[] { rootId.ToString() }, snapshot.RootIds);
		Assert.AreEqual(2, snapshot.Nodes.Count);
		Assert.AreEqual("Window", snapshot.Nodes[0].TypeName);
		Assert.AreEqual(childId.ToString(), snapshot.Nodes[0].ChildIds[0]);
		Assert.AreEqual(rootId.ToString(), snapshot.Nodes[1].ParentId);
		Assert.AreEqual("MainWindow", snapshot.Nodes[0].Properties["Name"]);
		Assert.AreEqual(true, snapshot.Nodes[0].Properties["IsVisible"]);
		Assert.AreEqual("Save", snapshot.Nodes[1].Properties["Content"]);
		Assert.AreEqual(new[] { "IsVisible", "Name" }, snapshot.RequestedProperties);
		Assert.AreEqual(2, snapshot.Metadata["nodeCount"]);
		Assert.IsInstanceOf<DateTimeOffset>(snapshot.Metadata["generatedUtc"]);
	}

	[Test]
	public void FromNodesRejectsNodesMissingRequiredIds()
	{
		var nodes = new List<Dictionary<string, object?>>
		{
			new()
			{
				["TypeName"] = "Window",
				["Properties"] = new Dictionary<string, object?>(),
			},
		};

		Assert.Throws<InvalidOperationException>(() => VisualTreeSnapshot.FromNodes(nodes, new string[0]));
	}

	[Test]
	public void GetVisualTreeCommandReturnsSnapshotOnlyWhenRequested()
	{
		var nodes = CreateNodes();
		var treeService = new TreeService(new HashSet<string> { "Name" })
		{
			AllNodes = nodes,
		};
		object? snapshotResponse = null;
		object? legacyResponse = null;

		GetVisualTreeCommand.Process(CreateCommand(new Dictionary<string, object>
		{
			["AsSnapshot"] = true,
			["PropNames"] = new[] { "Name" },
		}, response => snapshotResponse = response), treeService);
		GetVisualTreeCommand.Process(CreateCommand(new { PropNames = new[] { "Name" } }, response => legacyResponse = response), treeService);

		Assert.IsInstanceOf<VisualTreeSnapshot>(snapshotResponse);
		Assert.AreSame(nodes, legacyResponse);
	}

	private static Command CreateCommand(object value, Action<object> respond)
	{
		return new Command
		{
			Value = value,
			Respond = response => respond(response),
			CheckHasResponded = () => false,
		};
	}

	private static List<Dictionary<string, object?>> CreateNodes()
	{
		var rootId = Guid.NewGuid();
		return new List<Dictionary<string, object?>>
		{
			new()
			{
				["TargetId"] = rootId,
				["TypeName"] = "Window",
				["ParentId"] = null,
				["ChildIds"] = new string[0],
				["Properties"] = new Dictionary<string, object?>
				{
					["Name"] = WrappedArg<object>.Wrap("MainWindow"),
				},
			},
		};
	}
}
