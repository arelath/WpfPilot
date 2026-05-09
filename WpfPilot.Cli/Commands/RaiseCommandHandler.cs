namespace WpfPilot.Cli.Commands;

using System;
using System.CommandLine;
using System.IO;
using WpfPilot.AppDriverPayload.Commands;
using WpfPilot.Cli.Connection;
using WpfPilot.Cli.Output;
using WpfPilot.Cli.Services;
using WpfPilot.Cli.Targeting;

public sealed class RaiseCommandHandler : CommandHandlerBase
{
	public RaiseCommandHandler(CliCommonOptions commonOptions, CliRaiseOptions raiseOptions, TargetResolver? targetResolver = null, ICliAppSessionFactory? sessionFactory = null, TextWriter? output = null, TextWriter? error = null, CliResponseFactory? responseFactory = null)
		: base(commonOptions, output, error, responseFactory)
	{
		RaiseOptions = raiseOptions;
		TargetResolver = targetResolver ?? new TargetResolver();
		SessionFactory = sessionFactory ?? new CliAppSessionFactory();
	}

	public override int Invoke(ParseResult parseResult)
	{
		var eventName = parseResult.GetValue(RaiseOptions.EventName);
		if (string.IsNullOrWhiteSpace(eventName))
			return WriteError(parseResult, "raise", new CliError("invalid-arguments", "`--event` is required."));

		try
		{
			new ActionGate().EnsureAllowed(new ActionGateOptions(parseResult.GetValue(CommonOptions.AllowActions), parseResult.GetValue(CommonOptions.AllowArbitraryInvoke), false));
			var attach = CliAttachOptions.FromParseResult(parseResult, CommonOptions);
			using var session = SessionFactory.Attach(GetTargetSelector(parseResult), attach, TargetResolver);
			var target = ActionSupport.ResolveRequiredTarget(session, attach.TimeoutMs, parseResult, RaiseOptions.Selector, parseResult.GetValue(CommonOptions.UseShortIds));
			var command = CliAppSession.CreateCommand(nameof(KnownRoutedEventCommand));
			command["TargetId"] = target.TargetId;
			command["EventName"] = eventName;
			command["TimeoutMs"] = attach.TimeoutMs;
			var result = session.Send(command, attach.TimeoutMs);
			var after = parseResult.GetValue(CommonOptions.After) ?? "none";
			var afterSnapshot = ActionSupport.CreateAfterSnapshot(session, attach.TimeoutMs, after, target.TargetId);
			return WriteSuccess(parseResult, "raise", session.Target, new ActionCommandResult("raise", target, result, after, afterSnapshot));
		}
		catch (ArgumentException ex)
		{
			return WriteError(parseResult, "raise", new CliError("invalid-arguments", ex.Message));
		}
		catch (ActionGateException ex)
		{
			return WriteError(parseResult, "raise", new CliError(ex.Code, ex.Message));
		}
		catch (ElementResolutionException ex)
		{
			return WriteError(parseResult, "raise", new CliError(ex.Code, ex.Message, ex.Candidates));
		}
		catch (TargetResolutionException ex)
		{
			return WriteError(parseResult, "raise", new CliError(ex.Code, ex.Message));
		}
		catch (CliAppSessionException ex)
		{
			return WriteError(parseResult, "raise", new CliError(ex.Code, ex.Message));
		}
		catch (TimeoutException ex)
		{
			return WriteError(parseResult, "raise", new CliError("command-timeout", ex.Message));
		}
		catch (InvalidOperationException ex) when (ex.Message.StartsWith("App has exited.", StringComparison.Ordinal))
		{
			return WriteError(parseResult, "raise", new CliError("target-exited", ex.Message));
		}
	}

	private CliRaiseOptions RaiseOptions { get; }
	private TargetResolver TargetResolver { get; }
	private ICliAppSessionFactory SessionFactory { get; }
	private ActionCommandSupport ActionSupport { get; } = new ActionCommandSupport();
}

public sealed record RaiseCommandOptions(TargetSelector Target, int TimeoutMs);
