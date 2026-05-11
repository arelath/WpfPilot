namespace WpfPilot.Tests;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using NUnit.Framework;
using WpfPilot.AppDriverPayload.Commands;
using WpfPilot.Contracts;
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
	public void DeltaFromSnapshotsTracksAddedChangedAndRemovedNodes()
	{
		var previous = new VisualTreeSnapshot(
			new[] { "root" },
			new[]
			{
				Node("root", "Window", null, new[] { "old-child" }, new Dictionary<string, object?> { ["Name"] = "MainWindow" }),
				Node("old-child", "Button", "root", new string[0], new Dictionary<string, object?> { ["Content"] = "Save" }),
			},
			new[] { "Content", "Name" },
			new Dictionary<string, object?>());
		var current = new VisualTreeSnapshot(
			new[] { "root" },
			new[]
			{
				Node("root", "Window", null, new[] { "new-child" }, new Dictionary<string, object?> { ["Name"] = "MainWindow" }),
				Node("new-child", "TextBox", "root", new string[0], new Dictionary<string, object?> { ["Text"] = "Ready" }),
			},
			new[] { "Name", "Text" },
			new Dictionary<string, object?>());

		var delta = VisualTreeSnapshotDelta.FromSnapshots(previous, current);

		Assert.True(delta.IsDelta);
		Assert.True(delta.HasChanges);
		Assert.AreEqual(new[] { "new-child" }, delta.Added.Select(x => x.TargetId).ToArray());
		Assert.AreEqual(new[] { "root" }, delta.Changed.Select(x => x.TargetId).ToArray());
		Assert.AreEqual(new[] { "old-child" }, delta.RemovedTargetIds);
		Assert.AreEqual(new[] { "Name", "Text" }, delta.RequestedProperties);
		Assert.AreEqual(2, delta.Metadata["previousNodeCount"]);
		Assert.AreEqual(2, delta.Metadata["currentNodeCount"]);
		Assert.AreEqual(1, delta.Metadata["addedCount"]);
		Assert.AreEqual(1, delta.Metadata["changedCount"]);
		Assert.AreEqual(1, delta.Metadata["removedCount"]);
		Assert.IsInstanceOf<DateTimeOffset>(delta.Metadata["generatedUtc"]);
	}

	[Test]
	public void DeltaFromSnapshotsReportsEmptyDeltaForUnchangedTree()
	{
		var snapshot = new VisualTreeSnapshot(
			new[] { "root" },
			new[]
			{
				Node("root", "Window", null, new string[0], new Dictionary<string, object?> { ["Name"] = "MainWindow" }),
			},
			new[] { "Name" },
			new Dictionary<string, object?>());

		var delta = VisualTreeSnapshotDelta.FromSnapshots(snapshot, snapshot);

		Assert.True(delta.IsDelta);
		Assert.False(delta.HasChanges);
		Assert.IsEmpty(delta.Added);
		Assert.IsEmpty(delta.Changed);
		Assert.IsEmpty(delta.RemovedTargetIds);
		Assert.AreEqual(0, delta.Metadata["addedCount"]);
		Assert.AreEqual(0, delta.Metadata["changedCount"]);
		Assert.AreEqual(0, delta.Metadata["removedCount"]);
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
		var snapshotRequest = new GetVisualTreeCommandRequest(new[] { "Name" }, AsSnapshot: true);
		var legacyRequest = new GetVisualTreeCommandRequest(new[] { "Name" });

		GetVisualTreeCommand.Process(snapshotRequest, CreateCommand(snapshotRequest, response => snapshotResponse = response), treeService);
		GetVisualTreeCommand.Process(legacyRequest, CreateCommand(legacyRequest, response => legacyResponse = response), treeService);

		Assert.IsInstanceOf<VisualTreeSnapshot>(snapshotResponse);
		Assert.AreSame(nodes, legacyResponse);
	}

	[Test]
	public void FindElementCommandReturnsOnlyMatchingNodes()
	{
		var rootId = Guid.NewGuid();
		var buttonId = Guid.NewGuid();
		var nodes = new List<Dictionary<string, object?>>
		{
			new()
			{
				["TargetId"] = rootId,
				["TypeName"] = "Window",
				["ParentId"] = null,
				["ChildIds"] = new[] { buttonId.ToString() },
				["Properties"] = new Dictionary<string, object?>
				{
					["Name"] = WrappedArg<object>.Wrap("MainWindow"),
				},
			},
			new()
			{
				["TargetId"] = buttonId,
				["TypeName"] = "Button",
				["ParentId"] = rootId,
				["ChildIds"] = new string[0],
				["Properties"] = new Dictionary<string, object?>
				{
					["Name"] = WrappedArg<object>.Wrap("SaveButton"),
				},
			},
		};
		var treeService = new TreeService(new HashSet<string> { "Name" })
		{
			AllNodes = nodes,
		};
		Expression<Func<Element, bool?>> matcher = x => x["Name"] == "SaveButton";
		object? response = null;
		var request = new FindElementCommandRequest(new[] { "Name" }, Eval.SerializeCode(matcher));

		FindElementCommand.Process(
			request,
			CreateCommand(request, value => response = value),
			treeService);

		var findResponse = (FindElementCommandResponse) response!;
		Assert.AreEqual(1, findResponse.Nodes.Count);
		Assert.AreEqual(buttonId, findResponse.Nodes[0]["TargetId"]);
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

	private static VisualTreeNodeDto Node(
		string targetId,
		string typeName,
		string? parentId,
		IEnumerable<string> childIds,
		IDictionary<string, object?> properties)
	{
		return new VisualTreeNodeDto(targetId, typeName, parentId, childIds, properties);
	}
}
