namespace WpfPilot.AppDriverPayload.Commands;

using WpfPilot.Utility.WpfUtility.Tree;
using static WpfPilot.Interop.NamedPipeServer;

internal static class PingCommand
{
	public static void Process(Command command, TreeService treeService)
	{
		command.Respond(new
		{
			RootCount = treeService.RootTreeItem?.Children.Count ?? 0,
			NodeCount = treeService.AllNodes.Count,
		});
	}
}
