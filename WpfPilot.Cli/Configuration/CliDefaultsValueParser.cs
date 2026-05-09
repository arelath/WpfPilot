namespace WpfPilot.Cli.Configuration;

using System;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

public static class CliDefaultsValueParser
{
	public static JsonNode? Parse(CliDefaultsPathInfo path, string rawValue, bool json)
	{
		_ = path ?? throw new ArgumentNullException(nameof(path));

		if (!path.IsLeaf)
			throw new CliDefaultsEditException("invalid-config-path", $"Config path `{path.Path}` is an object. Set a leaf value instead.");

		var value = json ? ParseJson(rawValue) : ParseText(path, rawValue);
		ValidateType(path, value);
		return value;
	}

	private static JsonNode? ParseJson(string rawValue)
	{
		try
		{
			return JsonNode.Parse(rawValue);
		}
		catch (JsonException ex)
		{
			throw new CliDefaultsEditException("invalid-config-value", $"Value is not valid JSON: {ex.Message}", ex);
		}
	}

	private static JsonNode? ParseText(CliDefaultsPathInfo path, string rawValue)
	{
		var type = GetCoreType(path.ValueType);
		if (type == typeof(bool))
		{
			if (bool.TryParse(rawValue, out var value))
				return JsonValue.Create(value);

			throw InvalidValue(path, "Expected `true` or `false`.");
		}

		if (type == typeof(int))
		{
			if (int.TryParse(rawValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
				return JsonValue.Create(value);

			throw InvalidValue(path, "Expected an integer.");
		}

		if (type == typeof(string))
			return JsonValue.Create(rawValue);

		if (IsStringList(type))
			return ParseCsvStringList(path, rawValue);

		throw InvalidValue(path, $"Unsupported config value type `{path.ValueType.Name}`.");
	}

	private static JsonArray ParseCsvStringList(CliDefaultsPathInfo path, string rawValue)
	{
		var values = rawValue.Split(',');
		var array = new JsonArray();
		for (var index = 0; index < values.Length; index++)
		{
			var value = values[index].Trim();
			if (value.Length == 0)
				throw InvalidValue(path, $"List item {index} must be a non-empty string.");

			array.Add(value);
		}

		return array;
	}

	private static void ValidateType(CliDefaultsPathInfo path, JsonNode? value)
	{
		if (IsNull(value))
		{
			if (path.BuiltInDefaultIsNull)
				return;

			throw InvalidValue(path, "Null is not allowed for this config path.");
		}

		var type = GetCoreType(path.ValueType);
		if (type == typeof(bool))
		{
			if (value is JsonValue jsonValue && jsonValue.TryGetValue<bool>(out _))
				return;

			throw InvalidValue(path, "Expected a boolean value.");
		}

		if (type == typeof(int))
		{
			if (value is JsonValue jsonValue && jsonValue.TryGetValue<int>(out _))
				return;

			throw InvalidValue(path, "Expected an integer value.");
		}

		if (type == typeof(string))
		{
			if (value is JsonValue jsonValue && jsonValue.TryGetValue<string>(out _))
				return;

			throw InvalidValue(path, "Expected a string value.");
		}

		if (IsStringList(type))
		{
			if (value is not JsonArray jsonArray)
				throw InvalidValue(path, "Expected an array of strings.");

			for (var index = 0; index < jsonArray.Count; index++)
			{
				if (jsonArray[index] is not JsonValue item ||
					!item.TryGetValue<string>(out var text) ||
					string.IsNullOrWhiteSpace(text))
				{
					throw InvalidValue(path, $"List item {index} must be a non-empty string.");
				}
			}

			return;
		}

		throw InvalidValue(path, $"Unsupported config value type `{path.ValueType.Name}`.");
	}

	private static Type GetCoreType(Type type)
	{
		return Nullable.GetUnderlyingType(type) ?? type;
	}

	private static bool IsStringList(Type type)
	{
		return type == typeof(System.Collections.Generic.List<string>);
	}

	private static bool IsNull(JsonNode? value)
	{
		return value is null || value.GetValueKind() == JsonValueKind.Null;
	}

	private static CliDefaultsEditException InvalidValue(CliDefaultsPathInfo path, string message)
	{
		return new CliDefaultsEditException("invalid-config-value", $"Invalid value for `{path.Path}`. {message}");
	}
}
