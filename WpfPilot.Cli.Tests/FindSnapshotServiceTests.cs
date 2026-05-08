namespace WpfPilot.Cli.Tests;

using System.Collections.Generic;
using NUnit.Framework;
using WpfPilot.Cli.Services;

[TestFixture]
public sealed class FindSnapshotServiceTests
{
	[Test]
	public void FindMatchesCommonStringFilters()
	{
		var snapshot = CreateFlatTree();
		var service = new FindSnapshotService();

		Assert.AreEqual("save", service.Find(snapshot, Options(type: "Button")).Matches[0].TargetId);
		Assert.AreEqual("cancel", service.Find(snapshot, Options(typeContains: "but")).Matches[1].TargetId);
		Assert.AreEqual("save", service.Find(snapshot, Options(name: "SaveButton")).Matches[0].TargetId);
		Assert.AreEqual("save", service.Find(snapshot, Options(automationId: "save-action")).Matches[0].TargetId);
		Assert.AreEqual("cancel", service.Find(snapshot, Options(text: "cel")).Matches[0].TargetId);
	}

	[Test]
	public void FindMatchesPropertyEqualsContainsAndRegex()
	{
		var snapshot = CreateFlatTree();
		var service = new FindSnapshotService();

		Assert.AreEqual("save", service.Find(snapshot, Options(equals: new Dictionary<string, string> { ["Name"] = "SaveButton" })).Matches[0].TargetId);
		Assert.AreEqual("cancel", service.Find(snapshot, Options(contains: new Dictionary<string, string> { ["Content"] = "anc" })).Matches[0].TargetId);
		Assert.AreEqual("save", service.Find(snapshot, Options(regex: new Dictionary<string, string> { ["AutomationProperties.AutomationId"] = "^save" })).Matches[0].TargetId);
	}

	[Test]
	public void FindAppliesVisibilityEnabledCaseSensitivityLimitAndIncludeOptions()
	{
		var snapshot = CreateFlatTree();
		var service = new FindSnapshotService();

		Assert.AreEqual(2, service.Find(snapshot, Options(typeContains: "Button", visible: true)).TotalMatches);
		Assert.AreEqual(1, service.Find(snapshot, Options(typeContains: "Button", enabled: true)).TotalMatches);
		Assert.AreEqual(0, service.Find(snapshot, Options(name: "savebutton", caseSensitive: true)).TotalMatches);

		var limited = service.Find(snapshot, Options(typeContains: "Button", limit: 1, includePath: false, includeProperties: false));
		Assert.True(limited.Truncated);
		Assert.AreEqual(1, limited.Count);
		Assert.AreEqual(string.Empty, limited.Matches[0].Path);
		Assert.IsEmpty(limited.Matches[0].Properties);
	}

	[Test]
	public void FindCanIncludeChildrenAndAncestors()
	{
		var snapshot = CreateFlatTree();
		var service = new FindSnapshotService();

		var root = service.Find(snapshot, Options(name: "Main", includeChildren: true)).Matches[0];
		Assert.AreEqual(new[] { "save", "cancel", "hidden" }, ToIds(root.Children));

		var save = service.Find(snapshot, Options(name: "SaveButton", includeAncestors: true)).Matches[0];
		Assert.AreEqual(new[] { "root" }, ToIds(save.Ancestors!));
	}

	private static FindSnapshotOptions Options(
		string? type = null,
		string? typeContains = null,
		string? name = null,
		string? automationId = null,
		string? text = null,
		IReadOnlyDictionary<string, string>? equals = null,
		IReadOnlyDictionary<string, string>? contains = null,
		IReadOnlyDictionary<string, string>? regex = null,
		bool visible = false,
		bool enabled = false,
		bool caseSensitive = false,
		int limit = 50,
		bool includePath = true,
		bool includeProperties = true,
		bool includeChildren = false,
		bool includeAncestors = false)
	{
		return new FindSnapshotOptions(
			type,
			typeContains,
			name,
			automationId,
			text,
			equals ?? new Dictionary<string, string>(),
			contains ?? new Dictionary<string, string>(),
			regex ?? new Dictionary<string, string>(),
			visible,
			enabled,
			caseSensitive,
			limit,
			includePath,
			includeProperties,
			includeChildren,
			includeAncestors);
	}

	private static IReadOnlyList<string> ToIds(IEnumerable<TreeNodeResult> nodes)
	{
		var result = new List<string>();
		foreach (var node in nodes)
			result.Add(node.TargetId);

		return result;
	}

	private static TreeSnapshotResult CreateFlatTree()
	{
		var nodes = new[]
		{
			new TreeNodeResult(
				"root",
				"Window",
				null,
				new[] { "save", "cancel", "hidden" },
				0,
				0,
				"/Window[0]",
				new Dictionary<string, object?>
				{
					["Name"] = "Main",
					["IsVisible"] = true,
					["IsEnabled"] = true,
				},
				new TreeNodeResult[0]),
			new TreeNodeResult(
				"save",
				"Button",
				"root",
				new string[0],
				1,
				0,
				"/Window[0]/Button[0]",
				new Dictionary<string, object?>
				{
					["Name"] = "SaveButton",
					["AutomationProperties.AutomationId"] = "save-action",
					["Content"] = "Save",
					["IsVisible"] = true,
					["IsEnabled"] = true,
				},
				new TreeNodeResult[0]),
			new TreeNodeResult(
				"cancel",
				"Button",
				"root",
				new string[0],
				1,
				1,
				"/Window[0]/Button[1]",
				new Dictionary<string, object?>
				{
					["Name"] = "CancelButton",
					["AutomationProperties.AutomationId"] = "cancel-action",
					["Content"] = "Cancel",
					["IsVisible"] = true,
					["IsEnabled"] = false,
				},
				new TreeNodeResult[0]),
			new TreeNodeResult(
				"hidden",
				"TextBlock",
				"root",
				new string[0],
				1,
				2,
				"/Window[0]/TextBlock[2]",
				new Dictionary<string, object?>
				{
					["Name"] = "HiddenLabel",
					["Text"] = "Secret",
					["IsVisible"] = false,
					["IsEnabled"] = true,
				},
				new TreeNodeResult[0]),
		};

		return new TreeSnapshotResult(
			"flat",
			new[] { "root" },
			nodes.Length,
			nodes.Length,
			false,
			nodes,
			new TreeNodeResult[0],
			new[] { "Name", "Content", "Text", "AutomationProperties.AutomationId", "IsVisible", "IsEnabled" });
	}
}
