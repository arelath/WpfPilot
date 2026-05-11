namespace WpfPilot.AppDriverPayload.Commands;

using System;
using System.Collections;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using WpfPilot.Contracts;
using WpfPilot.Utility.WpfUtility;
using static WpfPilot.Interop.NamedPipeServer;

internal static class KeyPressCommand
{
	public static void Process(Command command)
	{
		var request = CommandValueReader.Read<KeyPressCommandRequest>(command.Value);
		var rawKeys = request.Keys ?? throw new ArgumentNullException("Missing Keys property.");
		var delayMs = request.DelayMs;
		if (rawKeys is string stringKeys)
		{
			var groups = ParseKeyGroups(stringKeys);
			foreach (var group in groups)
			{
				new WpfPilot.Keyboard(() => { }).Press(group);
				if (delayMs > 0)
					Task.Delay(delayMs).GetAwaiter().GetResult();
			}

			command.Respond(StandardIpcResponse.Succeeded());
			return;
		}

		var keys = ((IEnumerable) rawKeys).Cast<object>().SelectMany(x => ParseKeyGroup(x.ToString() ?? string.Empty)).ToArray();
		new WpfPilot.Keyboard(() => { }).Press(keys);
		command.Respond(StandardIpcResponse.Succeeded());
	}

	private static Key[][] ParseKeyGroups(string value)
	{
		return value
			.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
			.Select(ParseKeyGroup)
			.Where(x => x.Length != 0)
			.ToArray();
	}

	private static Key[] ParseKeyGroup(string value)
	{
		return value
			.Split(new[] { '+' }, StringSplitOptions.RemoveEmptyEntries)
			.Select(ParseKey)
			.ToArray();
	}

	private static Key ParseKey(string value)
	{
		return (Key) Enum.Parse(typeof(Key), value.Trim(), ignoreCase: true);
	}
}
