namespace WpfPilot.Cli.Commands;

using System;
using System.CommandLine;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using WpfPilot.Cli.Connection;
using WpfPilot.Cli.Output;
using WpfPilot.Cli.Services;
using WpfPilot.Cli.Targeting;
using WpfPilot.Contracts;

public sealed class InvokeCommandHandler : CommandHandlerBase
{
	public InvokeCommandHandler(CliCommonOptions commonOptions, CliInvokeOptions invokeOptions, TargetResolver? targetResolver = null, ICliAppSessionFactory? sessionFactory = null, TextWriter? output = null, TextWriter? error = null, CliResponseFactory? responseFactory = null)
		: base(commonOptions, output, error, responseFactory)
	{
		InvokeOptions = invokeOptions;
		TargetResolver = targetResolver ?? new TargetResolver();
		SessionFactory = sessionFactory ?? new CliAppSessionFactory();
	}

	public override int Invoke(ParseResult parseResult)
	{
		var operation = parseResult.GetValue(InvokeOptions.Operation);
		var code = parseResult.GetValue(InvokeOptions.Code);
		if (string.IsNullOrWhiteSpace(operation) && string.IsNullOrWhiteSpace(code))
			return WriteError(parseResult, "invoke", new CliError("invalid-arguments", "`--operation` or `--code` is required."));

		return ExecuteWithStandardErrorHandling(parseResult, "invoke", () =>
		{
			new ActionGate().EnsureAllowed(new ActionGateOptions(parseResult.GetValue(CommonOptions.AllowActions), parseResult.GetValue(CommonOptions.AllowArbitraryInvoke), !string.IsNullOrWhiteSpace(code)));
			var codePayload = string.IsNullOrWhiteSpace(code) ? null : ParseCodePayload(code!);
			var attach = CliAttachOptions.FromParseResult(parseResult, CommonOptions);
			using var session = SessionFactory.Attach(GetTargetSelector(parseResult), attach, TargetResolver);
			var target = ActionSupport.ResolveRequiredTarget(session, attach.TimeoutMs, parseResult, InvokeOptions.Selector, parseResult.GetValue(CommonOptions.UseShortIds));
			var command = string.IsNullOrWhiteSpace(code) ?
				new KnownOperationCommandRequest(target.TargetId, operation!, attach.TimeoutMs).ToDictionary() :
				new InvokeCommandRequest(target.TargetId, codePayload!, attach.TimeoutMs).ToDictionary();
			var result = session.Send(command, attach.TimeoutMs);
			var after = parseResult.GetValue(CommonOptions.After) ?? "none";
			var afterSnapshot = ActionSupport.CreateAfterSnapshot(session, attach.TimeoutMs, after, target.TargetId);
			return WriteSuccess(parseResult, "invoke", session.Target, new ActionCommandResult("invoke", target, result, after, afterSnapshot));
		}, mapArgumentException: true);
	}

	private static JObject ParseCodePayload(string code)
	{
		try
		{
			return JObject.Parse(code);
		}
		catch (JsonException ex)
		{
			throw new ArgumentException("`--code` must be a valid JSON object payload.", ex);
		}
	}

	private CliInvokeOptions InvokeOptions { get; }
	private TargetResolver TargetResolver { get; }
	private ICliAppSessionFactory SessionFactory { get; }
	private ActionCommandSupport ActionSupport { get; } = new ActionCommandSupport();
}

public sealed record InvokeCommandOptions(TargetSelector Target, int TimeoutMs);
