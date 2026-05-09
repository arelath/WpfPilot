namespace WpfPilot.Cli.Commands;

using System;
using System.CommandLine;
using System.IO;
using WpfPilot.AppDriverPayload.Commands;
using WpfPilot.Cli.Connection;
using WpfPilot.Cli.Output;
using WpfPilot.Cli.Services;
using WpfPilot.Cli.Targeting;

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

		try
		{
			new ActionGate().EnsureAllowed(new ActionGateOptions(parseResult.GetValue(CommonOptions.AllowActions), parseResult.GetValue(CommonOptions.AllowArbitraryInvoke), false));
			using var session = SessionFactory.Attach(selector, attach, TargetResolver);
			var target = ActionSupport.ResolveOptionalTarget(session, attach.TimeoutMs, parseResult, TypeOptions.Selector, parseResult.GetValue(CommonOptions.UseShortIds));

			var command = CliAppSession.CreateCommand(nameof(TypeTextCommand));
			command["Text"] = text;
			command["ClearFirst"] = parseResult.GetValue(TypeOptions.ClearFirst);
			command["TimeoutMs"] = attach.TimeoutMs;
			if (target is not null)
				command["TargetId"] = target.TargetId;

			var result = session.Send(command, attach.TimeoutMs);
			var after = parseResult.GetValue(CommonOptions.After) ?? "none";
			var afterSnapshot = ActionSupport.CreateAfterSnapshot(session, attach.TimeoutMs, after, target?.TargetId);
			return WriteSuccess(parseResult, "type", session.Target, new ActionCommandResult("type", target, result, after, afterSnapshot));
		}
		catch (ArgumentException ex)
		{
			return WriteError(parseResult, "type", new CliError("invalid-arguments", ex.Message));
		}
		catch (ActionGateException ex)
		{
			return WriteError(parseResult, "type", new CliError(ex.Code, ex.Message));
		}
		catch (ElementResolutionException ex)
		{
			return WriteError(parseResult, "type", new CliError(ex.Code, ex.Message, ex.Candidates));
		}
		catch (TargetResolutionException ex)
		{
			return WriteError(parseResult, "type", new CliError(ex.Code, ex.Message));
		}
		catch (CliAppSessionException ex)
		{
			return WriteError(parseResult, "type", new CliError(ex.Code, ex.Message));
		}
		catch (TimeoutException ex)
		{
			return WriteError(parseResult, "type", new CliError("command-timeout", ex.Message));
		}
		catch (InvalidOperationException ex) when (ex.Message.StartsWith("App has exited.", StringComparison.Ordinal))
		{
			return WriteError(parseResult, "type", new CliError("target-exited", ex.Message));
		}
	}

	private CliTypeOptions TypeOptions { get; }
	private TargetResolver TargetResolver { get; }
	private ICliAppSessionFactory SessionFactory { get; }
	private ActionCommandSupport ActionSupport { get; } = new ActionCommandSupport();
}

public sealed record TypeCommandOptions(TargetSelector Target, int TimeoutMs);
