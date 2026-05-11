namespace WpfPilot.AppDriverPayload.Commands;

using System;
using WpfPilot.Contracts;
using WpfPilot.Interop;
using WpfPilot.Utility.WpfUtility.Tree;
using static WpfPilot.Interop.NamedPipeServer;

internal static class GetVisualTreeCommand
{
	public static void Process(Command command, TreeService treeService)
	{
		var request = CommandValueReader.Read<GetVisualTreeCommandRequest>(command.Value);
		var nodes = treeService.AllNodes;
		if (nodes.Count == 0)
			throw new InvalidOperationException("Unexpected TreeService state.");

		if (request.AsSnapshot)
		{
			command.Respond(VisualTreeSnapshot.FromNodes(nodes, request.PropNames ?? new string[0]));
			return;
		}

		command.Respond(nodes);
	}
}
