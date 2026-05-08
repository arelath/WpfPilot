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

public sealed class SelectorsCommandHandler : CommandHandlerBase
{
	public SelectorsCommandHandler(
		CliCommonOptions commonOptions,
		CliSelectorsOptions selectorsOptions,
		TargetResolver? targetResolver = null,
		ICliAppSessionFactory? sessionFactory = null,
		TreeSnapshotService? treeSnapshotService = null,
		SelectorSuggestionService? selectorSuggestionService = null,
		TextWriter? output = null,
		TextWriter? error = null,
		CliResponseFactory? responseFactory = null)
		: base(commonOptions, output, error, responseFactory)
	{
		SelectorsOptions = selectorsOptions ?? throw new ArgumentNullException(nameof(selectorsOptions));
		TargetResolver = targetResolver ?? new TargetResolver();
		SessionFactory = sessionFactory ?? new CliAppSessionFactory();
		TreeSnapshotService = treeSnapshotService ?? new TreeSnapshotService();
		SelectorSuggestionService = selectorSuggestionService ?? new SelectorSuggestionService();
	}

	public override int Invoke(ParseResult parseResult)
	{
		var selector = GetTargetSelector(parseResult);
		var attachOptions = CliAttachOptions.FromParseResult(parseResult, CommonOptions);
		var targetId = parseResult.GetValue(SelectorsOptions.TargetId);
		if (string.IsNullOrWhiteSpace(targetId))
			return WriteError(parseResult, "selectors", new CliError("invalid-arguments", "`--target-id` is required."));

		var commandOptions = new SelectorsCommandOptions(selector, attachOptions.TimeoutMs, attachOptions.AllowInject, attachOptions.PipeId, targetId);

		try
		{
			using var session = SessionFactory.Attach(selector, attachOptions, TargetResolver);
			var tree = FetchTree(session, attachOptions.TimeoutMs);
			var node = tree.Nodes.FirstOrDefault(x => x.TargetId == targetId);
			if (node is null)
				return WriteError(parseResult, "selectors", new CliError("stale-target", $"TargetId `{targetId}` was not found in the current visual tree.", commandOptions), session.Target);

			return WriteSuccess(parseResult, "selectors", session.Target, new
			{
				targetId,
				suggestions = SelectorSuggestionService.Suggest(node),
			});
		}
		catch (TargetResolutionException ex)
		{
			return WriteError(parseResult, "selectors", new CliError(ex.Code, ex.Message, commandOptions));
		}
		catch (CliAppSessionException ex)
		{
			return WriteError(parseResult, "selectors", new CliError(ex.Code, ex.Message, commandOptions));
		}
		catch (TimeoutException ex)
		{
			return WriteError(parseResult, "selectors", new CliError("command-timeout", ex.Message, commandOptions));
		}
		catch (InvalidOperationException ex) when (ex.Message.StartsWith("App has exited.", StringComparison.Ordinal))
		{
			return WriteError(parseResult, "selectors", new CliError("target-exited", ex.Message, commandOptions));
		}
	}

	private TreeSnapshotResult FetchTree(ICliAppSession session, int timeoutMs)
	{
		var command = CliAppSession.CreateCommand(nameof(GetVisualTreeCommand));
		command["AsSnapshot"] = true;
		command["PropNames"] = NodeCommandHandler.GetNodePropertyNames();
		command["TimeoutMs"] = timeoutMs;
		var response = session.Send(command, timeoutMs);
		if (response is not VisualTreeSnapshot snapshot)
			throw new CliAppSessionException("protocol-error", "The target returned an unexpected visual tree response.");

		return TreeSnapshotService.Shape(snapshot, new TreeSnapshotOptions("flat", -1, int.MaxValue, IncludeHidden: true));
	}

	private CliSelectorsOptions SelectorsOptions { get; }
	private TargetResolver TargetResolver { get; }
	private ICliAppSessionFactory SessionFactory { get; }
	private TreeSnapshotService TreeSnapshotService { get; }
	private SelectorSuggestionService SelectorSuggestionService { get; }
}

public sealed record SelectorsCommandOptions(TargetSelector Target, int TimeoutMs, bool AllowInject, string? PipeId, string TargetId);
