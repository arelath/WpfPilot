namespace WpfPilot.AppDriverPayload.Commands;

using WpfPilot.Contracts;
using WpfPilot.Utility.WpfUtility.Tree;
using static WpfPilot.Interop.NamedPipeServer;

internal static class PingCommand
{
	public static void Process(PingCommandRequest request, Command command, TreeService treeService)
	{
		command.Respond(new PingCommandResponse(
			treeService.RootTreeItem?.Children.Count ?? 0,
			treeService.AllNodes.Count));
	}
}
