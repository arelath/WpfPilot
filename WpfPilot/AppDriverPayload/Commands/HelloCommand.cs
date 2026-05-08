namespace WpfPilot.AppDriverPayload.Commands;

using System.Reflection;
using static WpfPilot.Interop.NamedPipeServer;

internal static class HelloCommand
{
	public const int ProtocolVersion = 1;

	public static void Process(Command command, string pipeName, bool isReusable)
	{
		command.Respond(new
		{
			ProtocolVersion,
			PayloadVersion = typeof(HelloCommand).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ??
				typeof(HelloCommand).Assembly.GetName().Version?.ToString(),
			PipeName = pipeName,
			IsReusable = isReusable,
		});
	}
}
