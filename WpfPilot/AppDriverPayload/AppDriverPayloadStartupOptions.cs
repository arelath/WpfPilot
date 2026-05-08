namespace WpfPilot.AppDriverPayload;

using System;
using System.Linq;

internal sealed class AppDriverPayloadStartupOptions
{
	private AppDriverPayloadStartupOptions(string pipeName, string dllPath, string? mode)
	{
		PipeName = pipeName;
		DllPath = dllPath;
		Mode = mode;
	}

	public static AppDriverPayloadStartupOptions Parse(string args)
	{
		_ = args ?? throw new ArgumentNullException(nameof(args));

		var split = args.Split('?');
		if (split.Length < 2)
			throw new ArgumentException("Payload startup arguments must include pipe name and DLL path.", nameof(args));

		var modeOption = split
			.Skip(2)
			.Select(ParseOption)
			.FirstOrDefault(x => string.Equals(x.Name, "mode", StringComparison.OrdinalIgnoreCase));
		var mode = modeOption?.Value;

		return new AppDriverPayloadStartupOptions(split[0], split[1], mode);
	}

	public bool IsReusableCliMode => string.Equals(Mode, "ReusableCli", StringComparison.OrdinalIgnoreCase);

	public string PipeName { get; }
	public string DllPath { get; }
	public string? Mode { get; }

	private static StartupOption ParseOption(string value)
	{
		var separatorIndex = value.IndexOf('=');
		if (separatorIndex < 0)
			return new StartupOption(value, string.Empty);

		return new StartupOption(value.Substring(0, separatorIndex), value.Substring(separatorIndex + 1));
	}

	private sealed class StartupOption
	{
		public StartupOption(string name, string value)
		{
			Name = name;
			Value = value;
		}

		public string Name { get; }
		public string Value { get; }
	}
}
