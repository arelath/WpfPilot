namespace WpfPilot.Contracts;

using System.Collections.Generic;
using System.Reflection;

public static class IpcCommandExtensions
{
	public static Dictionary<string, object> ToDictionary(this IpcCommand command)
	{
		var result = new Dictionary<string, object>();
		foreach (var property in command.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public))
		{
			var value = property.GetValue(command);
			if (value is null)
				continue;

			result[property.Name] = value;
		}

		return result;
	}
}
