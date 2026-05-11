namespace WpfPilot.AppDriverPayload.Commands;

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;
using WpfPilot.Contracts;
using WpfPilot.Interop;
using WpfPilot.Utility.WpfUtility;
using WpfPilot.Utility.WpfUtility.Tree;
using static WpfPilot.Interop.NamedPipeServer;
using Node = System.Collections.Generic.Dictionary<string, object?>;

internal static class FindElementCommand
{
	public static void Process(Command command, TreeService treeService)
	{
		var request = CommandValueReader.Read<FindElementCommandRequest>(command.Value);
		var matcher = ArgsMapper.MapSingle(request.MatcherCode) as Delegate ??
			throw new ArgumentException($"Cannot convert type '{request.MatcherCode.GetType()}' to '{typeof(Delegate)}'.");

		var elementLookup = BuildElementLookup(treeService.AllNodes);
		var matchedNodes = new List<Node>();

		foreach (var node in treeService.AllNodes)
		{
			var targetId = node[ProtocolConstants.Properties.TargetId]?.ToString();
			if (targetId is null || !elementLookup.TryGetValue(targetId, out var elements))
				continue;

			if (IsMatch(matcher, elements[0]))
			{
				matchedNodes.Add(node);
				if (request.MaxMatches > 0 && matchedNodes.Count >= request.MaxMatches)
					break;
			}
		}

		command.Respond(new FindElementCommandResponse(matchedNodes));
	}

	private static bool IsMatch(Delegate matcher, Element element)
	{
		var result = matcher.DynamicInvoke(element);
		return result is bool boolResult && boolResult;
	}

	private static Dictionary<string, List<Element>> BuildElementLookup(IEnumerable<Node> nodes)
	{
		var nodeList = nodes.ToList();
		var elementLookup = new Dictionary<string, List<Element>>();

		foreach (var node in nodeList)
		{
			var targetId = node[ProtocolConstants.Properties.TargetId]?.ToString();
			if (targetId is null)
				continue;

			elementLookup[targetId] = new List<Element>
			{
				CreateElement(node, elementLookup),
			};
		}

		return elementLookup;
	}

	private static Element CreateElement(Node node, IReadOnlyDictionary<string, List<Element>> elementLookup)
	{
		var targetId = node[ProtocolConstants.Properties.TargetId]?.ToString() ??
			throw new InvalidOperationException("Visual tree node is missing TargetId.");
		var typeName = node["TypeName"]?.ToString() ??
			throw new InvalidOperationException("Visual tree node is missing TypeName.");
		node.TryGetValue("ParentId", out var parentIdObject);
		node.TryGetValue("ChildIds", out var childIdsObject);

		return new Element(
			targetId,
			typeName,
			parentIdObject?.ToString(),
			GetStringValues(childIdsObject).ToArray(),
			UnwrapProperties(node),
			elementLookup,
			DummyChannel,
			_ => { },
			() => { },
			_ => { },
			() => { });
	}

	private static IReadOnlyDictionary<string, object> UnwrapProperties(Node node)
	{
		if (!node.TryGetValue("Properties", out var propertiesObject))
			return new Dictionary<string, object>();

		if (propertiesObject is IDictionary<string, object?> genericProperties)
		{
			return genericProperties
				.Where(x => x.Value is not null)
				.ToDictionary(
					x => x.Key,
					x => PropInfo.GetPropertyValue(x.Value, ProtocolConstants.Properties.Value)!);
		}

		if (propertiesObject is IDictionary<string, object> objectProperties)
		{
			return objectProperties
				.Where(x => x.Value is not null)
				.ToDictionary(
					x => x.Key,
					x => PropInfo.GetPropertyValue(x.Value, ProtocolConstants.Properties.Value)!);
		}

		if (propertiesObject is not IDictionary properties)
			return new Dictionary<string, object>();

		var unwrappedProperties = new Dictionary<string, object>();
		foreach (var entry in properties)
		{
			if (entry is not DictionaryEntry property)
				continue;

			var value = PropInfo.GetPropertyValue(property.Value, ProtocolConstants.Properties.Value);
			if (value is not null)
				unwrappedProperties[property.Key.ToString()!] = value;
		}

		return unwrappedProperties;
	}

	private static IEnumerable<string> GetStringValues(object? value)
	{
		if (value is null)
			yield break;

		if (value is string stringValue)
		{
			yield return stringValue;
			yield break;
		}

		if (value is IEnumerable enumerable)
		{
			foreach (var item in enumerable)
			{
				if (item is not null)
					yield return item.ToString()!;
			}
		}
	}

	private static readonly NamedPipeClient DummyChannel = (NamedPipeClient) FormatterServices.GetUninitializedObject(typeof(NamedPipeClient));
}
