namespace WpfPilot.Cli.Commands;

using System.CommandLine;
using WpfPilot.AppDriverPayload.Commands;
using WpfPilot.Cli.Connection;
using WpfPilot.Cli.Output;
using WpfPilot.Cli.Services;
using WpfPilot.Cli.Targeting;

public sealed class InvokeCommandHandler : CommandHandlerBase
{
	public InvokeCommandHandler(CliCommonOptions commonOptions, CliInvokeOptions invokeOptions, TargetResolver? targetResolver = null, ICliAppSessionFactory? sessionFactory = null)
		: base(commonOptions)
	{
		InvokeOptions = invokeOptions;
		TargetResolver = targetResolver ?? new TargetResolver();
		SessionFactory = sessionFactory ?? new CliAppSessionFactory();
	}

	public override int Invoke(ParseResult parseResult)
	{
		var targetId = parseResult.GetValue(InvokeOptions.TargetId);
		var operation = parseResult.GetValue(InvokeOptions.Operation);
		var code = parseResult.GetValue(InvokeOptions.Code);
		if (string.IsNullOrWhiteSpace(targetId) || (string.IsNullOrWhiteSpace(operation) && string.IsNullOrWhiteSpace(code)))
			return WriteError(parseResult, "invoke", new CliError("invalid-arguments", "`--target-id` and `--operation` or `--code` are required."));

		try
		{
			new ActionGate().EnsureAllowed(new ActionGateOptions(parseResult.GetValue(CommonOptions.AllowActions), parseResult.GetValue(CommonOptions.AllowArbitraryInvoke), !string.IsNullOrWhiteSpace(code)));
			var attach = CliAttachOptions.FromParseResult(parseResult, CommonOptions);
			using var session = SessionFactory.Attach(GetTargetSelector(parseResult), attach, TargetResolver);
			var command = CliAppSession.CreateCommand(string.IsNullOrWhiteSpace(code) ? nameof(KnownOperationCommand) : nameof(InvokeCommand));
			command["TargetId"] = targetId;
			if (string.IsNullOrWhiteSpace(code))
				command["Operation"] = operation!;
			else
				command["Code"] = code!;

			var result = session.Send(command, attach.TimeoutMs);
			return WriteSuccess(parseResult, "invoke", session.Target, new ActionCommandResult("invoke", null, result, parseResult.GetValue(CommonOptions.After) ?? "none", null));
		}
		catch (ActionGateException ex)
		{
			return WriteError(parseResult, "invoke", new CliError(ex.Code, ex.Message));
		}
		catch (TargetResolutionException ex)
		{
			return WriteError(parseResult, "invoke", new CliError(ex.Code, ex.Message));
		}
		catch (CliAppSessionException ex)
		{
			return WriteError(parseResult, "invoke", new CliError(ex.Code, ex.Message));
		}
	}

	private CliInvokeOptions InvokeOptions { get; }
	private TargetResolver TargetResolver { get; }
	private ICliAppSessionFactory SessionFactory { get; }
}

public sealed record InvokeCommandOptions(TargetSelector Target, int TimeoutMs);
