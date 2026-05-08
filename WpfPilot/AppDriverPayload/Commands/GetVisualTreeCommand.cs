namespace WpfPilot.AppDriverPayload.Commands;

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using WpfPilot.Interop;
using WpfPilot.Utility.WpfUtility;
using WpfPilot.Utility.WpfUtility.Tree;
using static WpfPilot.Interop.NamedPipeServer;

internal static class GetVisualTreeCommand
{
	public static void Process(Command command, TreeService treeService)
	{
		var nodes = treeService.AllNodes;
		if (nodes.Count == 0)
			throw new InvalidOperationException("Unexpected TreeService state.");

		if (GetCommandValue(command.Value, "AsSnapshot") is true)
		{
			command.Respond(VisualTreeSnapshot.FromNodes(nodes, GetRequestedProperties(command.Value)));
			return;
		}

		command.Respond(nodes);
	}

	private static IEnumerable<string> GetRequestedProperties(object commandValue)
	{
		var propNames = GetCommandValue(commandValue, "PropNames");
		if (propNames is string propName)
			return new[] { propName };

		if (propNames is IEnumerable enumerable)
		{
			return enumerable
				.Cast<object?>()
				.Where(x => x is not null)
				.Select(x => x!.ToString()!)
				.ToArray();
		}

		return new string[0];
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
}
