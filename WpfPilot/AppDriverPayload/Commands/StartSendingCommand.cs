namespace WpfPilot.AppDriverPayload.Commands;

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using WpfPilot.Utility.WpfUtility;
using static WpfPilot.Interop.NamedPipeServer;

internal static class StartSendingCommand
{
	public static void Process(Command command, ReusablePipeSession? session)
	{
		if (session is null)
			throw new InvalidOperationException("StartSendingCommand requires a reusable session.");

		var streamKind = GetCommandValue(command.Value, "StreamKind")?.ToString() ?? throw new ArgumentNullException("Missing StreamKind property.");
		command.HoldConnectionOpen?.Invoke();

		var subscription = session.StartSubscription(
			streamKind,
			command.ConnectionId,
			command.TrySend is null ? (Func<object, bool>?) null : value => command.TrySend(value),
			GetCommandIntValue(command.Value, "IntervalMs") ?? 1_000,
			GetCommandStringValues(command.Value, "PropNames"),
			GetCommandValue(command.Value, "Format")?.ToString() ?? "png",
			GetCommandValue(command.Value, "TargetId")?.ToString());

		command.Respond(new
		{
			SubscriptionId = subscription.SubscriptionId,
			StreamKind = subscription.Kind,
			Status = "started",
		});
	}

	private static object? GetCommandValue(object commandValue, string name)
	{
		if (commandValue is IDictionary<string, object> dictionary &&
			dictionary.TryGetValue(name, out var dictionaryValue))
		{
			return dictionaryValue;
		}

		return PropInfo.GetPropertyValue(commandValue, name);
	}

	private static int? GetCommandIntValue(object commandValue, string name)
	{
		var value = GetCommandValue(commandValue, name);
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

	private static IEnumerable<string> GetCommandStringValues(object commandValue, string name)
	{
		var value = GetCommandValue(commandValue, name);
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
}
