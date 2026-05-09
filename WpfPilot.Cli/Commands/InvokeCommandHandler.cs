namespace WpfPilot.Cli.Commands;

using System;
using System.CommandLine;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using WpfPilot.AppDriverPayload.Commands;
using WpfPilot.Cli.Connection;
using WpfPilot.Cli.Output;
using WpfPilot.Cli.Services;
using WpfPilot.Cli.Targeting;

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

		try
		{
			new ActionGate().EnsureAllowed(new ActionGateOptions(parseResult.GetValue(CommonOptions.AllowActions), parseResult.GetValue(CommonOptions.AllowArbitraryInvoke), !string.IsNullOrWhiteSpace(code)));
			var codePayload = string.IsNullOrWhiteSpace(code) ? null : ParseCodePayload(code!);
			var attach = CliAttachOptions.FromParseResult(parseResult, CommonOptions);
			using var session = SessionFactory.Attach(GetTargetSelector(parseResult), attach, TargetResolver);
			var target = ActionSupport.ResolveRequiredTarget(session, attach.TimeoutMs, parseResult, InvokeOptions.Selector, parseResult.GetValue(CommonOptions.UseShortIds));
			var command = CliAppSession.CreateCommand(string.IsNullOrWhiteSpace(code) ? nameof(KnownOperationCommand) : nameof(InvokeCommand));
			command["TargetId"] = target.TargetId;
			if (string.IsNullOrWhiteSpace(code))
				command["Operation"] = operation!;
			else
				command["Code"] = codePayload!;

			command["TimeoutMs"] = attach.TimeoutMs;
			var result = session.Send(command, attach.TimeoutMs);
			var after = parseResult.GetValue(CommonOptions.After) ?? "none";
			var afterSnapshot = ActionSupport.CreateAfterSnapshot(session, attach.TimeoutMs, after, target.TargetId);
			return WriteSuccess(parseResult, "invoke", session.Target, new ActionCommandResult("invoke", target, result, after, afterSnapshot));
		}
		catch (ArgumentException ex)
		{
			return WriteError(parseResult, "invoke", new CliError("invalid-arguments", ex.Message));
		}
		catch (ActionGateException ex)
		{
			return WriteError(parseResult, "invoke", new CliError(ex.Code, ex.Message));
		}
		catch (ElementResolutionException ex)
		{
			return WriteError(parseResult, "invoke", new CliError(ex.Code, ex.Message, ex.Candidates));
		}
		catch (TargetResolutionException ex)
		{
			return WriteError(parseResult, "invoke", new CliError(ex.Code, ex.Message));
		}
		catch (CliAppSessionException ex)
		{
			return WriteError(parseResult, "invoke", new CliError(ex.Code, ex.Message));
		}
		catch (TimeoutException ex)
		{
			return WriteError(parseResult, "invoke", new CliError("command-timeout", ex.Message));
		}
		catch (InvalidOperationException ex) when (ex.Message.StartsWith("App has exited.", StringComparison.Ordinal))
		{
			return WriteError(parseResult, "invoke", new CliError("target-exited", ex.Message));
		}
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
