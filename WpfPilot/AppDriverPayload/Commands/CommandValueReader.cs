namespace WpfPilot.AppDriverPayload.Commands;

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using WpfPilot.Interop;
using WpfPilot.Utility.WpfUtility;

internal static class CommandValueReader
{
	public static T Read<T>(object commandValue)
	{
		return MessagePacker.ConvertTo<T>(commandValue);
	}

	public static object Read(Type requestType, object commandValue)
	{
		_ = requestType ?? throw new ArgumentNullException(nameof(requestType));

		var method = typeof(MessagePacker).GetMethod(nameof(MessagePacker.ConvertTo)) ??
			throw new MissingMethodException(typeof(MessagePacker).FullName, nameof(MessagePacker.ConvertTo));
		return method.MakeGenericMethod(requestType).Invoke(null, new[] { commandValue }) ??
			throw new InvalidOperationException($"Failed to deserialize command value as {requestType}.");
	}

	public static object? GetValue(object commandValue, string name)
	{
		_ = name ?? throw new ArgumentNullException(nameof(name));
		if (commandValue is null)
			return null;

		if (commandValue is IDictionary<string, object?> genericDictionary &&
			genericDictionary.TryGetValue(name, out var genericValue))
		{
			return Unwrap(genericValue);
		}

		if (commandValue is IDictionary dictionary)
		{
			foreach (object? entryObject in dictionary)
			{
				if (!(entryObject is DictionaryEntry entry))
					continue;

				if (string.Equals(entry.Key?.ToString(), name, StringComparison.Ordinal))
					return Unwrap(entry.Value);
			}
		}

		if (commandValue is JObject jObject &&
			jObject.TryGetValue(name, StringComparison.Ordinal, out var token))
		{
			return Unwrap(token);
		}

		return Unwrap(PropInfo.GetPropertyValue(commandValue, name));
	}

	public static string GetRequiredString(object commandValue, string name)
	{
		return GetValue(commandValue, name)?.ToString() ??
			throw new ArgumentNullException($"Missing {name} property.");
	}

	public static string? GetOptionalString(object commandValue, string name)
	{
		return GetValue(commandValue, name)?.ToString();
	}

	public static bool GetBoolean(object commandValue, string name)
	{
		var value = GetValue(commandValue, name);
		if (value is bool boolValue)
			return boolValue;

		return bool.TryParse(value?.ToString(), out var parsed) && parsed;
	}

	public static int? GetInt32(object commandValue, string name)
	{
		var value = GetValue(commandValue, name);
		if (value is null)
			return null;

		try
		{
			return Convert.ToInt32(value);
		}
		catch
		{
			return null;
		}
	}

	public static IEnumerable<string> GetStringValues(object commandValue, string name)
	{
		var value = GetValue(commandValue, name);
		if (value is null)
			return new string[0];

		if (value is string stringValue)
			return new[] { stringValue };

		if (value is IEnumerable enumerable)
		{
			return enumerable
				.Cast<object?>()
				.Where(x => x is not null)
				.Select(x => x!.ToString()!)
				.ToArray();
		}

		return new[] { value.ToString()! };
	}

	private static object? Unwrap(object? value)
	{
		return value switch
		{
			null => null,
			JValue jValue => jValue.Value,
			JArray jArray => jArray.Select(Unwrap).ToArray(),
			JObject jObject => jObject.ToObject<Dictionary<string, object?>>(),
			JToken jToken => jToken.ToObject<object>(),
			_ => value,
		};
	}
}
