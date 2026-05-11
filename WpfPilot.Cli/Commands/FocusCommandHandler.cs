namespace WpfPilot.Cli.Commands;

using System;
using System.CommandLine;
using System.IO;
using WpfPilot.Cli.Connection;
using WpfPilot.Cli.Output;
using WpfPilot.Cli.Services;
using WpfPilot.Cli.Targeting;
using WpfPilot.Contracts;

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

		return ExecuteWithStandardErrorHandling(parseResult, "focus", () =>
		{
			new ActionGate().EnsureAllowed(new ActionGateOptions(parseResult.GetValue(CommonOptions.AllowActions), parseResult.GetValue(CommonOptions.AllowArbitraryInvoke), false));
			using var session = SessionFactory.Attach(selector, attach, TargetResolver);
			var target = ActionSupport.ResolveRequiredTarget(session, attach.TimeoutMs, parseResult, FocusOptions.Selector, parseResult.GetValue(CommonOptions.UseShortIds));
			var command = new FocusCommandRequest(target.TargetId, attach.TimeoutMs).ToDictionary();
			var result = session.Send(command, attach.TimeoutMs);
			var after = parseResult.GetValue(CommonOptions.After) ?? "none";
			var afterSnapshot = ActionSupport.CreateAfterSnapshot(session, attach.TimeoutMs, after, target.TargetId);
			return WriteSuccess(parseResult, "focus", session.Target, new ActionCommandResult("focus", target, result, after, afterSnapshot));
		}, mapArgumentException: true);
	}

	private CliFocusOptions FocusOptions { get; }
	private TargetResolver TargetResolver { get; }
	private ICliAppSessionFactory SessionFactory { get; }
	private ActionCommandSupport ActionSupport { get; } = new ActionCommandSupport();
}

public sealed record FocusCommandOptions(TargetSelector Target, int TimeoutMs);
