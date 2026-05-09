namespace WpfPilot.Cli.Tests;

using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using WpfPilot.Cli.Services;
using WpfPilot.Cli.Targeting;

[TestFixture]
public sealed class ElementResolverTests
{
	[Test]
	public void ResolveReturnsExactTargetId()
	{
		var node = new ElementResolver().Resolve(CreateTree(), new ElementSelector(TargetId: "save"));

		Assert.AreEqual("save", node.TargetId);
	}

	[Test]
	public void ResolveThrowsStaleTargetForMissingTargetId()
	{
		var exception = Assert.Throws<ElementResolutionException>(() => new ElementResolver().Resolve(CreateTree(), new ElementSelector(TargetId: "missing")));

		Assert.AreEqual("stale-target", exception!.Code);
	}

	[Test]
	public void ResolveCanUseShortGuidTargetIdSuffix()
	{
		const string targetId = "11111111-2222-3333-4444-555566667777";
		var tree = CreateTree(new TreeNodeResult(targetId, "Button", "root", new string[0], 1, 3, "/Window[0]/Button[3]", new Dictionary<string, object?> { ["IsVisible"] = true }, new TreeNodeResult[0]));

		var node = new ElementResolver().Resolve(tree, new ElementSelector(TargetId: "66667777"));

		Assert.AreEqual(targetId, node.TargetId);
	}

	[Test]
	public void ResolveHonorsUseShortIdsFlag()
	{
		const string targetId = "11111111-2222-3333-4444-555566667777";
		var tree = CreateTree(new TreeNodeResult(targetId, "Button", "root", new string[0], 1, 3, "/Window[0]/Button[3]", new Dictionary<string, object?> { ["IsVisible"] = true }, new TreeNodeResult[0]));

		var exception = Assert.Throws<ElementResolutionException>(() => new ElementResolver().Resolve(tree, new ElementSelector(TargetId: "66667777"), useShortIds: false));

		Assert.AreEqual("stale-target", exception!.Code);
	}

	[Test]
	public void ResolveReportsAmbiguousShortGuidTargetIdSuffix()
	{
		var tree = CreateTree(
			new TreeNodeResult("11111111-2222-3333-4444-555566667777", "Button", "root", new string[0], 1, 3, "/Window[0]/Button[3]", new Dictionary<string, object?> { ["IsVisible"] = true }, new TreeNodeResult[0]),
			new TreeNodeResult("aaaaaaaa-bbbb-cccc-dddd-eeee66667777", "Button", "root", new string[0], 1, 4, "/Window[0]/Button[4]", new Dictionary<string, object?> { ["IsVisible"] = true }, new TreeNodeResult[0]));

		var exception = Assert.Throws<ElementResolutionException>(() => new ElementResolver().Resolve(tree, new ElementSelector(TargetId: "66667777")));

		Assert.AreEqual("ambiguous-target", exception!.Code);
	}

	[Test]
	public void ResolveThrowsAmbiguousTargetUnlessFirstOrIndexIsSpecified()
	{
		var resolver = new ElementResolver();
		var ambiguous = Assert.Throws<ElementResolutionException>(() => resolver.Resolve(CreateTree(), new ElementSelector(Type: "Button")));

		Assert.AreEqual("ambiguous-target", ambiguous!.Code);
		Assert.AreEqual("save", resolver.Resolve(CreateTree(), new ElementSelector(Type: "Button", First: true)).TargetId);
		Assert.AreEqual("cancel", resolver.Resolve(CreateTree(), new ElementSelector(Type: "Button", Index: 1)).TargetId);
	}

	[Test]
	public void ResolveHonorsVisibleAndEnabledRequirements()
	{
		var resolver = new ElementResolver();

		Assert.AreEqual("save", resolver.Resolve(CreateTree(), new ElementSelector(Type: "Button", RequireEnabled: true)).TargetId);
		Assert.AreEqual("hidden", resolver.Resolve(CreateTree(), new ElementSelector(Text: "Secret")).TargetId);
		Assert.Throws<ElementResolutionException>(() => resolver.Resolve(CreateTree(), new ElementSelector(Text: "Secret", RequireVisible: true)));
	}

	[Test]
	public void ResolveRequiresSelector()
	{
		var exception = Assert.Throws<ElementResolutionException>(() => new ElementResolver().Resolve(CreateTree(), new ElementSelector()));

		Assert.AreEqual("invalid-arguments", exception!.Code);
	}

	private static TreeSnapshotResult CreateTree(params TreeNodeResult[] extraNodes)
	{
		var nodes = new[]
		{
			new TreeNodeResult("root", "Window", null, new[] { "save", "cancel", "hidden" }, 0, 0, "/Window[0]", new Dictionary<string, object?> { ["IsVisible"] = true, ["IsEnabled"] = true }, new TreeNodeResult[0]),
			new TreeNodeResult("save", "Button", "root", new string[0], 1, 0, "/Window[0]/Button[0]", new Dictionary<string, object?> { ["Name"] = "SaveButton", ["Content"] = "Save", ["IsVisible"] = true, ["IsEnabled"] = true }, new TreeNodeResult[0]),
			new TreeNodeResult("cancel", "Button", "root", new string[0], 1, 1, "/Window[0]/Button[1]", new Dictionary<string, object?> { ["Name"] = "CancelButton", ["Content"] = "Cancel", ["IsVisible"] = true, ["IsEnabled"] = false }, new TreeNodeResult[0]),
			new TreeNodeResult("hidden", "TextBlock", "root", new string[0], 1, 2, "/Window[0]/TextBlock[2]", new Dictionary<string, object?> { ["Text"] = "Secret", ["IsVisible"] = false, ["IsEnabled"] = true }, new TreeNodeResult[0]),
		}.Concat(extraNodes).ToArray();

		return new TreeSnapshotResult("flat", new[] { "root" }, nodes.Length, nodes.Length, false, nodes, new TreeNodeResult[0], new[] { "Name", "Content", "Text", "IsVisible", "IsEnabled" });
	}
}
