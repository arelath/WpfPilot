namespace WpfPilot.Cli.Commands;

using System;
using System.CommandLine;
using System.IO;
using WpfPilot.Cli.Connection;
using WpfPilot.Cli.Output;
using WpfPilot.Cli.Services;
using WpfPilot.Cli.Targeting;
using WpfPilot.Contracts;

public sealed class TypeCommandHandler : CommandHandlerBase
{
	public TypeCommandHandler(CliCommonOptions commonOptions, CliTypeOptions typeOptions, TargetResolver? targetResolver = null, ICliAppSessionFactory? sessionFactory = null, TextWriter? output = null, TextWriter? error = null, CliResponseFactory? responseFactory = null)
		: base(commonOptions, output, error, responseFactory)
	{
		TypeOptions = typeOptions;
		TargetResolver = targetResolver ?? new TargetResolver();
		SessionFactory = sessionFactory ?? new CliAppSessionFactory();
	}

	public override int Invoke(ParseResult parseResult)
	{
		var selector = GetTargetSelector(parseResult);
		var attach = CliAttachOptions.FromParseResult(parseResult, CommonOptions);
		var text = parseResult.GetValue(TypeOptions.Text);
		if (string.IsNullOrEmpty(text))
			return WriteError(parseResult, "type", new CliError("invalid-arguments", "`--text` is required."));

		return ExecuteWithStandardErrorHandling(parseResult, "type", () =>
		{
			new ActionGate().EnsureAllowed(new ActionGateOptions(parseResult.GetValue(CommonOptions.AllowActions), parseResult.GetValue(CommonOptions.AllowArbitraryInvoke), false));
			using var session = SessionFactory.Attach(selector, attach, TargetResolver);
			var target = ActionSupport.ResolveOptionalTarget(session, attach.TimeoutMs, parseResult, TypeOptions.Selector, parseResult.GetValue(CommonOptions.UseShortIds));

			var command = new TypeTextCommandRequest(
				text,
				target?.TargetId,
				parseResult.GetValue(TypeOptions.ClearFirst),
				attach.TimeoutMs).ToDictionary();
			var result = session.Send(command, attach.TimeoutMs);
			var after = parseResult.GetValue(CommonOptions.After) ?? "none";
			var afterSnapshot = ActionSupport.CreateAfterSnapshot(session, attach.TimeoutMs, after, target?.TargetId);
			return WriteSuccess(parseResult, "type", session.Target, new ActionCommandResult("type", target, result, after, afterSnapshot));
		}, mapArgumentException: true);
	}

	private CliTypeOptions TypeOptions { get; }
	private TargetResolver TargetResolver { get; }
	private ICliAppSessionFactory SessionFactory { get; }
	private ActionCommandSupport ActionSupport { get; } = new ActionCommandSupport();
}

public sealed record TypeCommandOptions(TargetSelector Target, int TimeoutMs);
