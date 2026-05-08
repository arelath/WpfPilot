#pragma warning disable

namespace WpfPilot.Interop;

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using Aq.ExpressionJsonSerializer;
using Newtonsoft.Json;
using WpfPilot.Utility;
using WpfPilot.Utility.WpfUtility;

internal static class ArgsMapper
{
	public static bool IsSerializable(object result)
	{
		try
		{
			var serialized = MessagePacker.Pack(WrappedArg<object>.Wrap(result));
			_ = MessagePacker.Unpack(serialized);
			return true;
		}
		catch
		{
			return false;
		}
	}

	public static dynamic[] Map(IReadOnlyList<dynamic> args)
	{
		return args.Select(MapSingle).ToArray()!;
	}

	public static dynamic? MapSingle(dynamic arg)
	{
		object? type;
		if (!TryGetValue((object) arg, "Type", out type))
			return arg;

		return type?.ToString() switch
		{
			Eval.EvalType => MapEvalArg(arg),
			WrappedArg<object>.WrappedArgType => MapArg(arg),
			_ => arg,
		};
	}

	private static dynamic? MapEvalArg(dynamic arg)
	{
		object? expressionJson;
		if (!TryGetValue((object) arg, "ExpressionJson", out expressionJson))
			throw new ArgumentException("Eval.ExpressionJson must be set.");
		if (expressionJson is not string expressionJsonString)
			throw new ArgumentException($"Eval.ExpressionJson must be a string.\nReceived: {Log.CreateLogString(expressionJson)}\nType: {expressionJson?.GetType()}");

		var expression = JsonConvert.DeserializeObject<LambdaExpression>(expressionJsonString, Settings);

		return expression.Compile();
	}

	private static dynamic? MapArg(dynamic arg)
	{
		object? value;
		if (!TryGetValue((object) arg, "Value", out value))
			throw new ArgumentException("Value must be set.");

		return value;
	}

	private static bool TryGetValue(object obj, string propertyName, out object? value)
	{
		if (obj is IDictionary<string, object?> genericDictionary)
			return genericDictionary.TryGetValue(propertyName, out value);

		if (obj is IDictionary dictionary)
		{
			foreach (DictionaryEntry entry in dictionary)
			{
				if (string.Equals(entry.Key?.ToString(), propertyName, StringComparison.Ordinal))
				{
					value = entry.Value;
					return true;
				}
			}
		}

		if (PropInfo.HasProperty(obj, propertyName))
		{
			value = PropInfo.GetPropertyValue(obj, propertyName);
			return true;
		}

		value = null;
		return false;
	}

	private static readonly JsonSerializerSettings Settings = new()
	{
		ContractResolver = new RobustContractResolver(),
		ConstructorHandling = ConstructorHandling.AllowNonPublicDefaultConstructor,
		Converters = { new ExpressionJsonConverter(Assembly.GetExecutingAssembly()) }
	};
}
