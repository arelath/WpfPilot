namespace WpfPilot.Cli.Commands;

using System;
using System.Collections.Generic;
using System.CommandLine;
using System.IO;
using System.Linq;
using WpfPilot.AppDriverPayload.Commands;
using WpfPilot.Cli.Connection;
using WpfPilot.Cli.Output;
using WpfPilot.Cli.Services;
using WpfPilot.Cli.Targeting;
using WpfPilot.Interop;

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
		var targetId = parseResult.GetValue(ClickOptions.TargetId);
		if (string.IsNullOrWhiteSpace(targetId))
			return WriteError(parseResult, "click", new CliError("invalid-arguments", "`--target-id` is required."));

		try
		{
			new ActionGate().EnsureAllowed(new ActionGateOptions(parseResult.GetValue(CommonOptions.AllowActions), parseResult.GetValue(CommonOptions.AllowArbitraryInvoke), false));
			using var session = SessionFactory.Attach(selector, attach, TargetResolver);
			var target = ResolveTarget(session, attach.TimeoutMs, targetId);
			var command = CliAppSession.CreateCommand(nameof(ClickCommand));
			command["TargetId"] = targetId;
			command["MouseButton"] = parseResult.GetValue(ClickOptions.Button) ?? "Left";
			command["TimeoutMs"] = attach.TimeoutMs;
			var result = session.Send(command, attach.TimeoutMs);
			return WriteSuccess(parseResult, "click", session.Target, new ActionCommandResult("click", target, result, parseResult.GetValue(CommonOptions.After) ?? "none", null));
		}
		catch (ActionGateException ex)
		{
			return WriteError(parseResult, "click", new CliError(ex.Code, ex.Message));
		}
		catch (ElementResolutionException ex)
		{
			return WriteError(parseResult, "click", new CliError(ex.Code, ex.Message, ex.Candidates));
		}
		catch (TargetResolutionException ex)
		{
			return WriteError(parseResult, "click", new CliError(ex.Code, ex.Message));
		}
		catch (CliAppSessionException ex)
		{
			return WriteError(parseResult, "click", new CliError(ex.Code, ex.Message));
		}
	}

	private static TreeNodeResult ResolveTarget(ICliAppSession session, int timeoutMs, string targetId)
	{
		var command = CliAppSession.CreateCommand(nameof(GetVisualTreeCommand));
		command["AsSnapshot"] = true;
		command["PropNames"] = NodeCommandHandler.GetNodePropertyNames();
		command["TimeoutMs"] = timeoutMs;
		var snapshot = (VisualTreeSnapshot) session.Send(command, timeoutMs);
		var tree = new TreeSnapshotService().Shape(snapshot, new TreeSnapshotOptions("flat", -1, int.MaxValue, true));
		return new ElementResolver().Resolve(tree, new ElementSelector(TargetId: targetId));
	}

	private CliClickOptions ClickOptions { get; }
	private TargetResolver TargetResolver { get; }
	private ICliAppSessionFactory SessionFactory { get; }
}

public sealed record ClickCommandOptions(TargetSelector Target, int TimeoutMs);
