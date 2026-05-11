namespace WpfPilot.Cli.Commands;

using System;
using System.Collections.Generic;
using System.CommandLine;
using System.IO;
using WpfPilot.Cli.Connection;
using WpfPilot.Cli.Output;
using WpfPilot.Cli.Services;
using WpfPilot.Cli.Targeting;
using WpfPilot.Contracts;

public sealed class ClickCommandHandler : CommandHandlerBase
{
	public ClickCommandHandler(CliCommonOptions commonOptions, CliClickOptions clickOptions, TargetResolver? targetResolver = null, ICliAppSessionFactory? sessionFactory = null, TextWriter? output = null, TextWriter? error = null, CliResponseFactory? responseFactory = null)
		: base(commonOptions, output, error, responseFactory)
	{
		ClickOptions = clickOptions;
		TargetResolver = targetResolver ?? new TargetResolver();
		SessionFactory = sessionFactory ?? new CliAppSessionFactory();
	}

	public override int Invoke(ParseResult parseResult)
	{
		var selector = GetTargetSelector(parseResult);
		var attach = CliAttachOptions.FromParseResult(parseResult, CommonOptions);

		return ExecuteWithStandardErrorHandling(parseResult, "click", () =>
		{
			new ActionGate().EnsureAllowed(new ActionGateOptions(parseResult.GetValue(CommonOptions.AllowActions), parseResult.GetValue(CommonOptions.AllowArbitraryInvoke), false));
			using var session = SessionFactory.Attach(selector, attach, TargetResolver);
			var target = ActionSupport.ResolveRequiredTarget(session, attach.TimeoutMs, parseResult, ClickOptions.Selector, parseResult.GetValue(CommonOptions.UseShortIds));
			var isDouble = parseResult.GetValue(ClickOptions.Double);
			var command = isDouble ?
				new KnownRoutedEventCommandRequest(target.TargetId, "MouseDoubleClick", attach.TimeoutMs).ToDictionary() :
				new ClickCommandRequest(target.TargetId, NormalizeButton(parseResult.GetValue(ClickOptions.Button)), attach.TimeoutMs).ToDictionary();
			var result = session.Send(command, attach.TimeoutMs);
			var after = parseResult.GetValue(CommonOptions.After) ?? "none";
			var afterSnapshot = ActionSupport.CreateAfterSnapshot(session, attach.TimeoutMs, after, target.TargetId);
			return WriteSuccess(parseResult, "click", session.Target, new ActionCommandResult("click", target, result, after, afterSnapshot));
		}, mapArgumentException: true);
	}

	private static string NormalizeButton(string? value)
	{
		return string.Equals(value, "right", StringComparison.OrdinalIgnoreCase) ? "Right" : "Left";
	}

	private CliClickOptions ClickOptions { get; }
	private TargetResolver TargetResolver { get; }
	private ICliAppSessionFactory SessionFactory { get; }
	private ActionCommandSupport ActionSupport { get; } = new ActionCommandSupport();
}

public sealed record ClickCommandOptions(TargetSelector Target, int TimeoutMs);
