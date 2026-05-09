namespace WpfPilot.Cli.Configuration;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;

public static class CliDefaultsPath
{
	public static CliDefaultsPathInfo Resolve(string path)
	{
		if (string.IsNullOrWhiteSpace(path))
			throw InvalidPath("Config path must not be empty.");

		if (path.Contains('[', StringComparison.Ordinal) || path.Contains(']', StringComparison.Ordinal))
			throw InvalidPath($"Config path `{path}` is not supported. Array indexes are not supported.");

		var parts = path.Split('.', StringSplitOptions.RemoveEmptyEntries);
		if (parts.Length == 0 || string.Join(".", parts) != path)
			throw InvalidPath($"Config path `{path}` is not valid.");

		var currentType = typeof(CliDefaults);
		PropertyInfo? property = null;
		foreach (var part in parts)
		{
			property = FindJsonProperty(currentType, part);
			if (property is null)
				throw InvalidPath($"Unknown config path `{path}`.");

			currentType = property.PropertyType;
		}

		var builtInValue = GetBuiltInValue(parts);
		var isReadOnly = string.Equals(path, "schemaVersion", StringComparison.Ordinal);
		return new CliDefaultsPathInfo(
			path,
			parts,
			currentType,
			IsLeafType(currentType),
			isReadOnly,
			IsJsonNull(builtInValue),
			builtInValue);
	}

	private static PropertyInfo? FindJsonProperty(Type type, string jsonName)
	{
		return type.GetProperties(BindingFlags.Instance | BindingFlags.Public)
			.FirstOrDefault(x => string.Equals(ToJsonName(x.Name), jsonName, StringComparison.Ordinal));
	}

	private static string ToJsonName(string name)
	{
		return JsonNamingPolicy.CamelCase.ConvertName(name);
	}

	private static JsonNode? GetBuiltInValue(string[] parts)
	{
		JsonNode? node = CliDefaultsStore.CreateBuiltInDocument();
		foreach (var part in parts)
		{
			if (node is not JsonObject jsonObject || !jsonObject.TryGetPropertyValue(part, out node))
				throw InvalidPath($"Unknown config path `{string.Join(".", parts)}`.");
		}

		return node?.DeepClone();
	}

	private static bool IsLeafType(Type type)
	{
		type = Nullable.GetUnderlyingType(type) ?? type;
		return type == typeof(string) ||
			type == typeof(bool) ||
			type == typeof(int) ||
			type == typeof(System.Collections.Generic.List<string>);
	}

	private static bool IsJsonNull(JsonNode? node)
	{
		return node is null || node.GetValueKind() == JsonValueKind.Null;
	}

	private static CliDefaultsEditException InvalidPath(string message)
	{
		return new CliDefaultsEditException("invalid-config-path", message);
	}
}

public sealed record CliDefaultsPathInfo(
	string Path,
	IReadOnlyList<string> Parts,
	Type ValueType,
	bool IsLeaf,
	bool IsReadOnly,
	bool BuiltInDefaultIsNull,
	JsonNode? BuiltInValue);
