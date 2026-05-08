namespace WpfPilot.Interop;

internal sealed class AppDriverOptions
{
	public bool OwnsProcess { get; set; } = true;
	public bool ReusesPipe { get; set; }
	public string? PipeName { get; set; }
	public string? DllRootDirectory { get; set; }
	public string? PayloadStartupArguments { get; set; }
	public int InjectionTimeoutMs { get; set; } = 30_000;
}
