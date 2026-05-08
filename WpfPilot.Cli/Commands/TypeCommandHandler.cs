namespace WpfPilot.Cli.Commands;

using System;
using System.CommandLine;
using System.IO;
using WpfPilot.AppDriverPayload.Commands;
using WpfPilot.Cli.Connection;
using WpfPilot.Cli.Output;
using WpfPilot.Cli.Services;
using WpfPilot.Cli.Targeting;
using WpfPilot.Interop;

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
			TreeNodeResult? target = null;
			var targetId = parseResult.GetValue(TypeOptions.TargetId);
			if (!string.IsNullOrWhiteSpace(targetId))
				target = ResolveTarget(session, attach.TimeoutMs, targetId);

			var command = CliAppSession.CreateCommand(nameof(TypeTextCommand));
			command["Text"] = text;
			command["TimeoutMs"] = attach.TimeoutMs;
			if (!string.IsNullOrWhiteSpace(targetId))
				command["TargetId"] = targetId;

			var result = session.Send(command, attach.TimeoutMs);
			return WriteSuccess(parseResult, "type", session.Target, new ActionCommandResult("type", target, result, parseResult.GetValue(CommonOptions.After) ?? "none", null));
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

	private CliTypeOptions TypeOptions { get; }
	private TargetResolver TargetResolver { get; }
	private ICliAppSessionFactory SessionFactory { get; }
}

public sealed record TypeCommandOptions(TargetSelector Target, int TimeoutMs);
