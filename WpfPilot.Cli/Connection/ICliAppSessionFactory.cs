namespace WpfPilot.Cli.Connection;

using WpfPilot.Cli.Targeting;

public interface ICliAppSessionFactory
{
	ICliAppSession Attach(TargetSelector selector, CliAttachOptions options, TargetResolver targetResolver);
}
