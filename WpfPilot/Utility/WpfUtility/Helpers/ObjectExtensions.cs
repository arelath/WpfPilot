namespace WpfPilot.Utility.WpfUtility.Helpers;

using System;
using System.Runtime.CompilerServices;

internal static class ObjectExtensions
{
	private static readonly ConditionalWeakTable<object, RefId> Ids = new();

	public static Guid GetRefId<T>(this T obj)
	{
		if (obj == null)
			return default;

		return Ids.GetOrCreateValue(obj).Id;
	}

	public static string GetTargetIdString<T>(this T obj)
	{
		return obj switch
		{
			null => string.Empty,
			IStableTargetId stableTarget => stableTarget.TargetId,
			_ => obj.GetRefId().ToString(),
		};
	}

	public static object GetTargetId<T>(this T obj)
	{
		return obj switch
		{
			null => Guid.Empty,
			IStableTargetId stableTarget => stableTarget.TargetId,
			_ => obj.GetRefId(),
		};
	}

	private class RefId
	{
		public Guid Id { get; } = Guid.NewGuid();
	}
}

internal interface IStableTargetId
{
	string TargetId { get; }
}
