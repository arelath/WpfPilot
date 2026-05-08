namespace WpfPilot.Cli.Commands;

using System;
using System.CommandLine;
using WpfPilot.AppDriverPayload.Commands;
using WpfPilot.Cli.Connection;
using WpfPilot.Cli.Output;
using WpfPilot.Cli.Services;
using WpfPilot.Cli.Targeting;

public sealed class SetCommandHandler : CommandHandlerBase
{
	public SetCommandHandler(CliCommonOptions commonOptions, CliSetOptions setOptions, TargetResolver? targetResolver = null, ICliAppSessionFactory? sessionFactory = null)
		: base(commonOptions)
	{
		SetOptions = setOptions;
		TargetResolver = targetResolver ?? new TargetResolver();
		SessionFactory = sessionFactory ?? new CliAppSessionFactory();
	}

	public override int Invoke(ParseResult parseResult)
	{
		var targetId = parseResult.GetValue(SetOptions.TargetId);
		var property = parseResult.GetValue(SetOptions.Property);
		var value = parseResult.GetValue(SetOptions.Value);
		if (string.IsNullOrWhiteSpace(targetId) || string.IsNullOrWhiteSpace(property))
			return WriteError(parseResult, "set", new CliError("invalid-arguments", "`--target-id` and `--property` are required."));

		try
		{
			new ActionGate().EnsureAllowed(new ActionGateOptions(parseResult.GetValue(CommonOptions.AllowActions), parseResult.GetValue(CommonOptions.AllowArbitraryInvoke), false));
			var attach = CliAttachOptions.FromParseResult(parseResult, CommonOptions);
			using var session = SessionFactory.Attach(GetTargetSelector(parseResult), attach, TargetResolver);
			var command = CliAppSession.CreateCommand(nameof(SetPropertyCommand));
			command["TargetId"] = targetId;
			command["PropertyName"] = property;
			command["PropertyValue"] = value ?? string.Empty;
			var result = session.Send(command, attach.TimeoutMs);
			return WriteSuccess(parseResult, "set", session.Target, new ActionCommandResult("set", null, result, parseResult.GetValue(CommonOptions.After) ?? "none", null));
		}
		catch (ActionGateException ex)
		{
			return WriteError(parseResult, "set", new CliError(ex.Code, ex.Message));
		}
		catch (TargetResolutionException ex)
		{
			return WriteError(parseResult, "set", new CliError(ex.Code, ex.Message));
		}
		catch (CliAppSessionException ex)
		{
			return WriteError(parseResult, "set", new CliError(ex.Code, ex.Message));
		}
	}

	private CliSetOptions SetOptions { get; }
	private TargetResolver TargetResolver { get; }
	private ICliAppSessionFactory SessionFactory { get; }
}

public sealed record SetCommandOptions(TargetSelector Target, int TimeoutMs);
