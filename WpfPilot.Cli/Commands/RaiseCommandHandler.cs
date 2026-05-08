namespace WpfPilot.Cli.Commands;

using System.CommandLine;
using WpfPilot.AppDriverPayload.Commands;
using WpfPilot.Cli.Connection;
using WpfPilot.Cli.Output;
using WpfPilot.Cli.Services;
using WpfPilot.Cli.Targeting;

public sealed class RaiseCommandHandler : CommandHandlerBase
{
	public RaiseCommandHandler(CliCommonOptions commonOptions, CliRaiseOptions raiseOptions, TargetResolver? targetResolver = null, ICliAppSessionFactory? sessionFactory = null)
		: base(commonOptions)
	{
		RaiseOptions = raiseOptions;
		TargetResolver = targetResolver ?? new TargetResolver();
		SessionFactory = sessionFactory ?? new CliAppSessionFactory();
	}

	public override int Invoke(ParseResult parseResult)
	{
		var targetId = parseResult.GetValue(RaiseOptions.TargetId);
		var eventName = parseResult.GetValue(RaiseOptions.EventName);
		if (string.IsNullOrWhiteSpace(targetId) || string.IsNullOrWhiteSpace(eventName))
			return WriteError(parseResult, "raise", new CliError("invalid-arguments", "`--target-id` and `--event` are required."));

		try
		{
			new ActionGate().EnsureAllowed(new ActionGateOptions(parseResult.GetValue(CommonOptions.AllowActions), parseResult.GetValue(CommonOptions.AllowArbitraryInvoke), false));
			var attach = CliAttachOptions.FromParseResult(parseResult, CommonOptions);
			using var session = SessionFactory.Attach(GetTargetSelector(parseResult), attach, TargetResolver);
			var command = CliAppSession.CreateCommand(nameof(KnownRoutedEventCommand));
			command["TargetId"] = targetId;
			command["EventName"] = eventName;
			var result = session.Send(command, attach.TimeoutMs);
			return WriteSuccess(parseResult, "raise", session.Target, new ActionCommandResult("raise", null, result, parseResult.GetValue(CommonOptions.After) ?? "none", null));
		}
		catch (ActionGateException ex)
		{
			return WriteError(parseResult, "raise", new CliError(ex.Code, ex.Message));
		}
		catch (TargetResolutionException ex)
		{
			return WriteError(parseResult, "raise", new CliError(ex.Code, ex.Message));
		}
		catch (CliAppSessionException ex)
		{
			return WriteError(parseResult, "raise", new CliError(ex.Code, ex.Message));
		}
	}

	private CliRaiseOptions RaiseOptions { get; }
	private TargetResolver TargetResolver { get; }
	private ICliAppSessionFactory SessionFactory { get; }
}

public sealed record RaiseCommandOptions(TargetSelector Target, int TimeoutMs);
