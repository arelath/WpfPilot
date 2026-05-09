namespace WpfPilot.Cli.Targeting;

public interface IProcessNameCache
{
	int? TryGet(string processName);

	void Set(string processName, int pid);

	void Remove(string processName);
}
