namespace WpfPilot.Cli.Connection;

using WpfPilot.Cli.Targeting;

public sealed class CliAppSessionFactory : ICliAppSessionFactory
{
	public ICliAppSession Attach(TargetSelector selector, CliAttachOptions options, TargetResolver targetResolver)
	{
		return CliAppSession.Attach(selector, options, targetResolver);
	}
}
