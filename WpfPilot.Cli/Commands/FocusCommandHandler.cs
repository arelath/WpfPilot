namespace WpfPilot.Cli.Commands;

using System;
using System.CommandLine;
using System.IO;
using WpfPilot.AppDriverPayload.Commands;
using WpfPilot.Cli.Connection;
using WpfPilot.Cli.Output;
using WpfPilot.Cli.Services;
using WpfPilot.Cli.Targeting;

public sealed class FocusCommandHandler : CommandHandlerBase
{
	public FocusCommandHandler(CliCommonOptions commonOptions, CliFocusOptions focusOptions, TargetResolver? targetResolver = null, ICliAppSessionFactory? sessionFactory = null, TextWriter? output = null, TextWriter? error = null, CliResponseFactory? responseFactory = null)
		: base(commonOptions, output, error, responseFactory)
	{
		FocusOptions = focusOptions;
		TargetResolver = targetResolver ?? new TargetResolver();
		SessionFactory = sessionFactory ?? new CliAppSessionFactory();
	}

	public override int Invoke(ParseResult parseResult)
	{
		var selector = GetTargetSelector(parseResult);
		var attach = CliAttachOptions.FromParseResult(parseResult, CommonOptions);

		try
		{
			new ActionGate().EnsureAllowed(new ActionGateOptions(parseResult.GetValue(CommonOptions.AllowActions), parseResult.GetValue(CommonOptions.AllowArbitraryInvoke), false));
			using var session = SessionFactory.Attach(selector, attach, TargetResolver);
			var target = ActionSupport.ResolveRequiredTarget(session, attach.TimeoutMs, parseResult, FocusOptions.Selector, parseResult.GetValue(CommonOptions.UseShortIds));
			var command = CliAppSession.CreateCommand(nameof(FocusCommand));
			command["TargetId"] = target.TargetId;
			command["TimeoutMs"] = attach.TimeoutMs;
			var result = session.Send(command, attach.TimeoutMs);
			var after = parseResult.GetValue(CommonOptions.After) ?? "none";
			var afterSnapshot = ActionSupport.CreateAfterSnapshot(session, attach.TimeoutMs, after, target.TargetId);
			return WriteSuccess(parseResult, "focus", session.Target, new ActionCommandResult("focus", target, result, after, afterSnapshot));
		}
		catch (ArgumentException ex)
		{
			return WriteError(parseResult, "focus", new CliError("invalid-arguments", ex.Message));
		}
		catch (ActionGateException ex)
		{
			return WriteError(parseResult, "focus", new CliError(ex.Code, ex.Message));
		}
		catch (ElementResolutionException ex)
		{
			return WriteError(parseResult, "focus", new CliError(ex.Code, ex.Message, ex.Candidates));
		}
		catch (TargetResolutionException ex)
		{
			return WriteError(parseResult, "focus", new CliError(ex.Code, ex.Message));
		}
		catch (CliAppSessionException ex)
		{
			return WriteError(parseResult, "focus", new CliError(ex.Code, ex.Message));
		}
		catch (TimeoutException ex)
		{
			return WriteError(parseResult, "focus", new CliError("command-timeout", ex.Message));
		}
		catch (InvalidOperationException ex) when (ex.Message.StartsWith("App has exited.", StringComparison.Ordinal))
		{
			return WriteError(parseResult, "focus", new CliError("target-exited", ex.Message));
		}
	}

	private CliFocusOptions FocusOptions { get; }
	private TargetResolver TargetResolver { get; }
	private ICliAppSessionFactory SessionFactory { get; }
	private ActionCommandSupport ActionSupport { get; } = new ActionCommandSupport();
}

public sealed record FocusCommandOptions(TargetSelector Target, int TimeoutMs);
