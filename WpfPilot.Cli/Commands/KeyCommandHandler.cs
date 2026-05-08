namespace WpfPilot.Cli.Commands;

using System;
using System.CommandLine;
using System.IO;
using WpfPilot.AppDriverPayload.Commands;
using WpfPilot.Cli.Connection;
using WpfPilot.Cli.Output;
using WpfPilot.Cli.Services;
using WpfPilot.Cli.Targeting;

public sealed class KeyCommandHandler : CommandHandlerBase
{
	public KeyCommandHandler(CliCommonOptions commonOptions, CliKeyOptions keyOptions, TargetResolver? targetResolver = null, ICliAppSessionFactory? sessionFactory = null, TextWriter? output = null, TextWriter? error = null, CliResponseFactory? responseFactory = null)
		: base(commonOptions, output, error, responseFactory)
	{
		KeyOptions = keyOptions;
		TargetResolver = targetResolver ?? new TargetResolver();
		SessionFactory = sessionFactory ?? new CliAppSessionFactory();
	}

	public override int Invoke(ParseResult parseResult)
	{
		var selector = GetTargetSelector(parseResult);
		var attach = CliAttachOptions.FromParseResult(parseResult, CommonOptions);
		var keys = parseResult.GetValue(KeyOptions.Keys);
		if (string.IsNullOrWhiteSpace(keys))
			return WriteError(parseResult, "key", new CliError("invalid-arguments", "`--keys` is required."));

		try
		{
			new ActionGate().EnsureAllowed(new ActionGateOptions(parseResult.GetValue(CommonOptions.AllowActions), parseResult.GetValue(CommonOptions.AllowArbitraryInvoke), false));
			using var session = SessionFactory.Attach(selector, attach, TargetResolver);
			var command = CliAppSession.CreateCommand(nameof(KeyPressCommand));
			command["Keys"] = keys.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
			command["TimeoutMs"] = attach.TimeoutMs;
			var result = session.Send(command, attach.TimeoutMs);
			return WriteSuccess(parseResult, "key", session.Target, new ActionCommandResult("key", null, result, parseResult.GetValue(CommonOptions.After) ?? "none", null));
		}
		catch (ActionGateException ex)
		{
			return WriteError(parseResult, "key", new CliError(ex.Code, ex.Message));
		}
		catch (TargetResolutionException ex)
		{
			return WriteError(parseResult, "key", new CliError(ex.Code, ex.Message));
		}
		catch (CliAppSessionException ex)
		{
			return WriteError(parseResult, "key", new CliError(ex.Code, ex.Message));
		}
	}

	private CliKeyOptions KeyOptions { get; }
	private TargetResolver TargetResolver { get; }
	private ICliAppSessionFactory SessionFactory { get; }
}

public sealed record KeyCommandOptions(TargetSelector Target, int TimeoutMs);
