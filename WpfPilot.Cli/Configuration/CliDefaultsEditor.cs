namespace WpfPilot.Cli.Configuration;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

public sealed class CliDefaultsEditor
{
	public CliDefaultsEditor(string path)
	{
		if (string.IsNullOrWhiteSpace(path))
			throw new CliDefaultsException("Defaults path must not be empty.");

		Path = path;
	}

	public ConfigGetAllResult GetAll()
	{
		var document = CliDefaultsStore.LoadOrCreateDocument(Path);
		var builtIn = CliDefaultsStore.CreateBuiltInDocument();
		return new ConfigGetAllResult(Path, PruneDefaults(document.DeepClone(), builtIn) ?? new JsonObject());
	}

	public ConfigGetValueResult Get(string path)
	{
		var info = CliDefaultsPath.Resolve(path);
		var document = CliDefaultsStore.LoadOrCreateDocument(Path);
		return new ConfigGetValueResult(Path, info.Path, GetValue(document, info.Parts)?.DeepClone());
	}

	public ConfigEditResult Set(string path, string rawValue, bool json)
	{
		var info = CliDefaultsPath.Resolve(path);
		RequireEditableLeaf(info);

		var value = CliDefaultsValueParser.Parse(info, rawValue, json);
		var document = CliDefaultsStore.LoadOrCreateDocument(Path);
		var previousValue = GetValue(document, info.Parts)?.DeepClone();
		var candidate = document.DeepClone().AsObject();
		SetValue(candidate, info.Parts, value?.DeepClone());
		ValidateForEdit(candidate, info.Path);
		CliDefaultsStore.WriteAtomic(Path, candidate);

		return new ConfigEditResult(Path, info.Path, previousValue, value?.DeepClone(), !JsonNode.DeepEquals(previousValue, value));
	}

	public ConfigEditResult Clear(string path)
	{
		var info = CliDefaultsPath.Resolve(path);
		RequireEditableLeaf(info);

		var document = CliDefaultsStore.LoadOrCreateDocument(Path);
		var previousValue = GetValue(document, info.Parts)?.DeepClone();
		var value = info.BuiltInValue?.DeepClone();
		var candidate = document.DeepClone().AsObject();
		SetValue(candidate, info.Parts, value);
		ValidateForEdit(candidate, info.Path);
		CliDefaultsStore.WriteAtomic(Path, candidate);

		return new ConfigEditResult(Path, info.Path, previousValue, value?.DeepClone(), !JsonNode.DeepEquals(previousValue, value));
	}

	public ConfigResetResult Reset()
	{
		CliDefaultsStore.Reset(Path);
		return new ConfigResetResult(Path);
	}

	private static void RequireEditableLeaf(CliDefaultsPathInfo info)
	{
		if (info.IsReadOnly)
			throw new CliDefaultsEditException("invalid-config-path", $"Config path `{info.Path}` is read-only.");

		if (!info.IsLeaf)
			throw new CliDefaultsEditException("invalid-config-path", $"Config path `{info.Path}` is an object. Set or clear a leaf value instead.");
	}

	private static JsonNode? GetValue(JsonObject document, IReadOnlyList<string> parts)
	{
		JsonNode? node = document;
		foreach (var part in parts)
		{
			if (node is not JsonObject jsonObject || !jsonObject.TryGetPropertyValue(part, out node))
				return null;
		}

		return node;
	}

	private static void SetValue(JsonObject document, IReadOnlyList<string> parts, JsonNode? value)
	{
		var current = document;
		foreach (var part in parts.Take(parts.Count - 1))
		{
			if (current[part] is not JsonObject child)
				throw new CliDefaultsEditException("invalid-config", $"Defaults document is missing object `{part}`.");

			current = child;
		}

		current[parts[parts.Count - 1]] = value;
	}

	private static void ValidateForEdit(JsonObject document, string path)
	{
		try
		{
			CliDefaultsStore.ValidateDocument(document);
		}
		catch (CliDefaultsException ex)
		{
			throw new CliDefaultsEditException("invalid-config-value", $"Invalid value for `{path}`. {ex.Message}", ex);
		}
	}

	private static JsonNode? PruneUnset(JsonNode? node)
	{
		if (node is null || node.GetValueKind() == JsonValueKind.Null)
			return null;

		if (node is JsonObject jsonObject)
		{
			foreach (var propertyName in jsonObject.Select(x => x.Key).ToArray())
			{
				var value = PruneUnset(jsonObject[propertyName]);
				if (IsUnset(value))
					jsonObject.Remove(propertyName);
			}

			return jsonObject.Count == 0 ? null : jsonObject;
		}

		if (node is JsonArray jsonArray)
		{
			for (var index = jsonArray.Count - 1; index >= 0; index--)
			{
				var value = PruneUnset(jsonArray[index]);
				if (IsUnset(value))
					jsonArray.RemoveAt(index);
			}

			return jsonArray.Count == 0 ? null : jsonArray;
		}

		if (node is JsonValue jsonValue && jsonValue.TryGetValue<string>(out var text) && text.Length == 0)
			return null;

		return node;
	}

	private static JsonNode? PruneDefaults(JsonNode? current, JsonNode? builtIn)
	{
		current = PruneUnset(current);
		if (IsUnset(current))
			return null;

		if (!IsUnset(builtIn) && JsonNode.DeepEquals(current, builtIn))
			return null;

		if (current is JsonObject currentObject)
		{
			var builtInObject = builtIn as JsonObject;
			foreach (var propertyName in currentObject.Select(x => x.Key).ToArray())
			{
				JsonNode? builtInValue = null;
				var hasBuiltInValue = builtInObject is not null && builtInObject.TryGetPropertyValue(propertyName, out builtInValue);
				var value = hasBuiltInValue ?
					PruneDefaults(currentObject[propertyName], builtInValue) :
					PruneUnset(currentObject[propertyName]);

				if (IsUnset(value))
					currentObject.Remove(propertyName);
			}

			return currentObject.Count == 0 ? null : currentObject;
		}

		if (current is JsonArray currentArray)
			return currentArray.Count == 0 ? null : currentArray;

		return current;
	}

	private static bool IsUnset(JsonNode? node)
	{
		return node is null || node.GetValueKind() == JsonValueKind.Null;
	}

	private string Path { get; }
}

public sealed record ConfigGetAllResult(string DefaultsPath, JsonNode? Values);

public sealed record ConfigGetValueResult(string DefaultsPath, string Path, JsonNode? Value);

public sealed record ConfigEditResult(string DefaultsPath, string Path, JsonNode? PreviousValue, JsonNode? Value, bool Changed);

public sealed record ConfigResetResult(string DefaultsPath, bool Reset = true);
