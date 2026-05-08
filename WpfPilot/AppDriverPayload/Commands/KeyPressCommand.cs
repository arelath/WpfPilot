namespace WpfPilot.AppDriverPayload.Commands;

using System;
using System.Collections;
using System.Linq;
using System.Windows.Input;
using WpfPilot.Utility.WpfUtility;
using static WpfPilot.Interop.NamedPipeServer;

internal static class KeyPressCommand
{
	public static void Process(Command command)
	{
		var rawKeys = PropInfo.GetPropertyValue(command.Value, "Keys") ?? throw new ArgumentNullException("Missing Keys property.");
		var keys = rawKeys is string stringKeys ?
			stringKeys.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(ParseKey).ToArray() :
			((IEnumerable) rawKeys).Cast<object>().Select(x => ParseKey(x.ToString() ?? string.Empty)).ToArray();

		new WpfPilot.Keyboard(() => { }).Press(keys);
		command.Respond(new { Success = true });
	}

	private static Key ParseKey(string value)
	{
		return (Key) Enum.Parse(typeof(Key), value.Trim(), ignoreCase: true);
	}
}
