namespace WpfPilot.Cli.Tests;

using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using WpfPilot.Cli.Services;

[TestFixture]
public sealed class SelectorSuggestionServiceTests
{
	[Test]
	public void SuggestOrdersStableSelectorsByConfidence()
	{
		var node = new TreeNodeResult(
			"target-1",
			"Button",
			null,
			new string[0],
			0,
			0,
			"/Window[0]/Button[0]",
			new Dictionary<string, object?>
			{
				["AutomationProperties.AutomationId"] = "save-action",
				["AutomationProperties.Name"] = "Save action",
				["Name"] = "SaveButton",
				["Uid"] = "save-uid",
				["Content"] = "Save",
			},
			new TreeNodeResult[0]);

		var suggestions = new SelectorSuggestionService().Suggest(node);

		Assert.AreEqual("automation-id", suggestions[0].Kind);
		Assert.AreEqual("--automation-id save-action", suggestions[0].Selector);
		Assert.Greater(suggestions[0].Confidence, suggestions.Single(x => x.Kind == "name").Confidence);
		Assert.Less(suggestions.Single(x => x.Kind == "path").Confidence, suggestions.Single(x => x.Kind == "text").Confidence);
	}

	[Test]
	public void SuggestShortensGuidTargetIdSelectorByDefault()
	{
		var node = new TreeNodeResult(
			"11111111-2222-3333-4444-555566667777",
			"Button",
			null,
			new string[0],
			0,
			0,
			"/Window[0]/Button[0]",
			new Dictionary<string, object?>(),
			new TreeNodeResult[0]);

		var suggestions = new SelectorSuggestionService().Suggest(node);

		Assert.AreEqual("66667777", suggestions.Single(x => x.Kind == "target-id").Selector);
	}
}
