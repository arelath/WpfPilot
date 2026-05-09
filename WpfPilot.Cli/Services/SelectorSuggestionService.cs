namespace WpfPilot.Cli.Services;

using System;
using System.Collections.Generic;
using System.Linq;

public sealed class SelectorSuggestionService
{
	public IReadOnlyList<SelectorSuggestion> Suggest(TreeNodeResult node, bool useShortIds = true)
	{
		_ = node ?? throw new ArgumentNullException(nameof(node));

		var suggestions = new List<SelectorSuggestion>();
		AddPropertySuggestion(suggestions, node, "AutomationProperties.AutomationId", "automation-id", "--automation-id", 0.98);
		AddPropertySuggestion(suggestions, node, "AutomationProperties.Id", "automation-id", "--automation-id", 0.98);
		AddPropertySuggestion(suggestions, node, "AutomationProperties.Name", "automation-name", "--name", 0.9);
		AddPropertySuggestion(suggestions, node, "Name", "name", "--name", 0.85);
		AddPropertySuggestion(suggestions, node, "Uid", "uid", "--prop Uid", 0.8);
		AddFirstPropertySuggestion(suggestions, node, new[] { "Text", "Content", "Header" }, "text", "--text", 0.75);

		suggestions.Add(new SelectorSuggestion(
			"path",
			node.Path,
			0.45,
			"Structural path fallback."));
		suggestions.Add(new SelectorSuggestion(
			"target-id",
			TargetIdService.ToDisplayId(node.TargetId, useShortIds),
			0.4,
			"Current snapshot TargetId."));

		return suggestions
			.GroupBy(x => new { x.Kind, x.Selector })
			.Select(x => x.First())
			.OrderByDescending(x => x.Confidence)
			.ToArray();
	}

	private static void AddPropertySuggestion(
		List<SelectorSuggestion> suggestions,
		TreeNodeResult node,
		string propertyName,
		string kind,
		string optionName,
		double confidence)
	{
		if (!TryGetNonEmptyProperty(node, propertyName, out var value))
			return;

		suggestions.Add(new SelectorSuggestion(
			kind,
			$"{optionName} {Quote(value)}",
			confidence,
			$"Uses {propertyName}."));
	}

	private static void AddFirstPropertySuggestion(
		List<SelectorSuggestion> suggestions,
		TreeNodeResult node,
		IReadOnlyList<string> propertyNames,
		string kind,
		string optionName,
		double confidence)
	{
		foreach (var propertyName in propertyNames)
		{
			if (!TryGetNonEmptyProperty(node, propertyName, out var value))
				continue;

			suggestions.Add(new SelectorSuggestion(
				kind,
				$"{optionName} {Quote(value)}",
				confidence,
				$"Uses {propertyName}."));
			return;
		}
	}

	private static bool TryGetNonEmptyProperty(TreeNodeResult node, string propertyName, out string value)
	{
		value = string.Empty;
		if (!node.Properties.TryGetValue(propertyName, out var rawValue) || rawValue is null)
			return false;

		value = rawValue.ToString() ?? string.Empty;
		return value.Length != 0;
	}

	private static string Quote(string value)
	{
		return value.Contains(' ') ? $"\"{value}\"" : value;
	}
}

public sealed record SelectorSuggestion(string Kind, string Selector, double Confidence, string Reason);
