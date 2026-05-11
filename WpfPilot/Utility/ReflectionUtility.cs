namespace WpfPilot.Utility;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;

internal static class ReflectionUtility
{
	public static object? FindAndInvokeBestMatch(IReadOnlyList<MethodInfo> methods, object? target, object?[]? args)
	{
		args ??= new object[0];

		var method = methods.FirstOrDefault(x => ParametersMatch(x.GetParameters(), args)) ??
			throw new ArgumentException("Failed to match any methods.");

		try
		{
			return method.Invoke(target, args);
		}
		catch (TargetInvocationException e) when (e.InnerException is not null)
		{
			ExceptionDispatchInfo.Capture(e.InnerException).Throw();
			throw;
		}
	}

	public static IReadOnlyList<MethodInfo> GetCandidateMethods(Type type, string methodName, BindingFlags bindingFlags, object?[]? args)
	{
		args ??= new object[0];

		var methods = type.GetMethods(bindingFlags)
			.Where(x => x.Name == methodName)
			.Where(x => x.GetParameters().Length == args.Length)
			.Where(x => ParametersMatch(x.GetParameters(), args!))
			.ToList();

		methods.Sort((x, y) =>
		{
			// Prefer public methods, then internal, then private. `IsAssembly` == internal.
			var xAccess = x.IsPublic ? 0 : x.IsAssembly ? 1 : 2;
			var yAccess = y.IsPublic ? 0 : y.IsAssembly ? 1 : 2;
			var accessComparison = xAccess - yAccess;
			return accessComparison != 0 ?
				accessComparison :
				GetParameterMatchScore(x.GetParameters(), args).CompareTo(GetParameterMatchScore(y.GetParameters(), args));
		});

		return methods.AsReadOnly();
	}

	private static bool ParametersMatch(ParameterInfo[] parameterInfos, object?[] args)
	{
		if (parameterInfos.Length != args.Length)
			return false;

		for (var i = 0; i < parameterInfos.Length; i++)
		{
			var parameterType = GetEffectiveParameterType(parameterInfos[i].ParameterType);
			var arg = args[i];
			if (arg is null)
			{
				if (!CanAcceptNull(parameterType))
					return false;

				continue;
			}

			if (!ArgumentTypeMatches(parameterType, arg.GetType()))
				return false;
		}

		return true;
	}

	private static bool ArgumentTypeMatches(Type parameterType, Type argType)
	{
		var nullableType = Nullable.GetUnderlyingType(parameterType);
		if (nullableType is not null)
			return nullableType.IsAssignableFrom(argType);

		return parameterType.IsAssignableFrom(argType);
	}

	private static bool CanAcceptNull(Type parameterType)
	{
		return !parameterType.IsValueType || Nullable.GetUnderlyingType(parameterType) is not null;
	}

	private static Type GetEffectiveParameterType(Type parameterType)
	{
		return parameterType.IsByRef ? parameterType.GetElementType() ?? parameterType : parameterType;
	}

	private static int GetParameterMatchScore(ParameterInfo[] parameterInfos, object?[] args)
	{
		var score = 0;
		for (var i = 0; i < parameterInfos.Length; i++)
		{
			var arg = args[i];
			if (arg is null)
			{
				score++;
				continue;
			}

			var parameterType = GetEffectiveParameterType(parameterInfos[i].ParameterType);
			var argType = arg.GetType();
			var nullableType = Nullable.GetUnderlyingType(parameterType);
			if (parameterType == argType || nullableType == argType)
				continue;

			score++;
		}

		return score;
	}
}
