namespace WpfPilot.Cli.Services;

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using WpfPilot.Interop;

internal static class VisualTreeResponseReader
{
	public static bool TryReadSnapshot(
		object? response,
		IEnumerable<string> requestedProperties,
		out VisualTreeSnapshot snapshot)
	{
		if (response is VisualTreeSnapshot visualTreeSnapshot)
		{
			snapshot = visualTreeSnapshot;
			return true;
		}

		if (TryReadLegacyNodes(response, out var nodes))
		{
			snapshot = VisualTreeSnapshot.FromNodes(nodes, requestedProperties);
			return true;
		}

		snapshot = null!;
		return false;
	}

	private static bool TryReadLegacyNodes(object? response, out IReadOnlyList<Dictionary<string, object?>> nodes)
	{
		nodes = Array.Empty<Dictionary<string, object?>>();
		if (response is null or string)
			return false;

		var result = new List<Dictionary<string, object?>>();
		if (response is JArray jArray)
		{
			foreach (var token in jArray)
			{
				if (!TryReadLegacyNode(token, out var node))
					return false;

				result.Add(node);
			}
		}
		else if (response is IEnumerable enumerable)
		{
			foreach (var item in enumerable)
			{
				if (!TryReadLegacyNode(item, out var node))
					return false;

				result.Add(node);
			}
		}
		else
		{
			return false;
		}

		if (result.Count == 0 || result.Any(x => !x.ContainsKey("TargetId") || !x.ContainsKey("TypeName")))
			return false;

		nodes = result;
		return true;
	}

	private static bool TryReadLegacyNode(object? value, out Dictionary<string, object?> node)
	{
		node = new Dictionary<string, object?>(StringComparer.Ordinal);

		if (value is JObject jObject)
		{
			foreach (var property in jObject.Properties())
				node[property.Name] = NormalizeValue(property.Value);

			return true;
		}

		if (value is IDictionary dictionary)
		{
			foreach (DictionaryEntry entry in dictionary)
			{
				if (entry.Key is null)
					continue;

				node[entry.Key.ToString()!] = NormalizeValue(entry.Value);
			}

			return true;
		}

		return false;
	}

	private static object? NormalizeValue(object? value)
	{
		return value switch
		{
			JValue jValue => jValue.Value,
			JArray jArray => jArray.Select(NormalizeValue).ToArray(),
			JObject jObject => jObject.Properties().ToDictionary(
				x => x.Name,
				x => NormalizeValue(x.Value),
				StringComparer.Ordinal),
			IDictionary dictionary => NormalizeDictionary(dictionary),
			_ => value,
		};
	}

	private static Dictionary<string, object?> NormalizeDictionary(IDictionary dictionary)
	{
		var result = new Dictionary<string, object?>(StringComparer.Ordinal);
		foreach (DictionaryEntry entry in dictionary)
		{
			if (entry.Key is null)
				continue;

			result[entry.Key.ToString()!] = NormalizeValue(entry.Value);
		}

		return result;
	}
}
