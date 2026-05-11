namespace WpfPilot.Interop;

using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using WpfPilot.Utility.WpfUtility;

public sealed class VisualTreeSnapshot
{
	public VisualTreeSnapshot()
	{
		RootIds = new List<string>();
		Nodes = new List<VisualTreeNodeDto>();
		RequestedProperties = new List<string>();
		Metadata = new Dictionary<string, object?>();
	}

	public VisualTreeSnapshot(
		IEnumerable<string> rootIds,
		IEnumerable<VisualTreeNodeDto> nodes,
		IEnumerable<string> requestedProperties,
		IDictionary<string, object?> metadata)
	{
		RootIds = new List<string>(rootIds);
		Nodes = new List<VisualTreeNodeDto>(nodes);
		RequestedProperties = new List<string>(requestedProperties);
		Metadata = new Dictionary<string, object?>(metadata);
	}

	public List<string> RootIds { get; set; }
	public List<VisualTreeNodeDto> Nodes { get; set; }
	public List<string> RequestedProperties { get; set; }
	public Dictionary<string, object?> Metadata { get; set; }

	public static VisualTreeSnapshot FromNodes(
		IReadOnlyList<Dictionary<string, object?>> nodes,
		IEnumerable<string> requestedProperties)
	{
		_ = nodes ?? throw new ArgumentNullException(nameof(nodes));
		_ = requestedProperties ?? throw new ArgumentNullException(nameof(requestedProperties));

		var nodeDtos = nodes.Select(ToNodeDto).ToArray();
		return new VisualTreeSnapshot(
			nodeDtos.Where(x => x.ParentId is null).Select(x => x.TargetId),
			nodeDtos,
			requestedProperties.OrderBy(x => x, StringComparer.Ordinal).ToArray(),
			new Dictionary<string, object?>
			{
				["nodeCount"] = nodeDtos.Length,
				["generatedUtc"] = DateTimeOffset.UtcNow,
			});
	}

	private static VisualTreeNodeDto ToNodeDto(Dictionary<string, object?> node)
	{
		return new VisualTreeNodeDto(
			ToRequiredString(node, "TargetId"),
			ToRequiredString(node, "TypeName"),
			ToOptionalString(node.TryGetValue("ParentId", out var parentId) ? parentId : null),
			ToStringList(node.TryGetValue("ChildIds", out var childIds) ? childIds : null),
			ToPropertyDictionary(node.TryGetValue("Properties", out var properties) ? properties : null),
			ToOptionalString(node.TryGetValue("Framework", out var framework) ? framework : null));
	}

	private static string ToRequiredString(Dictionary<string, object?> node, string key)
	{
		if (!node.TryGetValue(key, out var value) || value is null)
			throw new InvalidOperationException($"Visual tree node is missing `{key}`.");

		return Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
	}

	private static string? ToOptionalString(object? value)
	{
		return value is null ? null : Convert.ToString(value, CultureInfo.InvariantCulture);
	}

	private static List<string> ToStringList(object? value)
	{
		if (value is null)
			return new List<string>();

		if (value is string stringValue)
			return new List<string> { stringValue };

		if (value is IEnumerable enumerable)
		{
			return enumerable
				.Cast<object?>()
				.Where(x => x is not null)
				.Select(x => Convert.ToString(x, CultureInfo.InvariantCulture)!)
				.ToList();
		}

		return new List<string> { Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty };
	}

	private static Dictionary<string, object?> ToPropertyDictionary(object? value)
	{
		var result = new Dictionary<string, object?>();
		if (value is null)
			return result;

		if (value is IDictionary genericDictionary)
		{
			foreach (var entryObject in genericDictionary)
			{
				if (!(entryObject is DictionaryEntry entry))
					continue;

				if (entry.Key is null)
					continue;

				result[entry.Key.ToString()!] = UnwrapPropertyValue(entry.Value);
			}
		}

		return result;
	}

	private static object? UnwrapPropertyValue(object? value)
	{
		if (value is null)
			return null;

		return PropInfo.HasProperty(value, "Value") ?
			PropInfo.GetPropertyValue(value, "Value") :
			value;
	}
}
