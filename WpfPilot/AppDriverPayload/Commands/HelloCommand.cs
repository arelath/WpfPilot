namespace WpfPilot.AppDriverPayload.Commands;

using System.Reflection;
using WpfPilot.Contracts;
using static WpfPilot.Interop.NamedPipeServer;

internal static class HelloCommand
{
	public const int ProtocolVersion = 1;

	public static void Process(HelloCommandRequest request, Command command, string pipeName, bool isReusable)
	{
		command.Respond(new HelloCommandResponse(
			ProtocolVersion,
			typeof(HelloCommand).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ??
				typeof(HelloCommand).Assembly.GetName().Version?.ToString(),
			pipeName,
			isReusable));
	}
}
