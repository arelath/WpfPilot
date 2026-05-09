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

public sealed class NodeCommandHandler : CommandHandlerBase
{
	public NodeCommandHandler(
		CliCommonOptions commonOptions,
		CliNodeOptions nodeOptions,
		TargetResolver? targetResolver = null,
		ICliAppSessionFactory? sessionFactory = null,
		TreeSnapshotService? treeSnapshotService = null,
		NodeSnapshotService? nodeSnapshotService = null,
		TextWriter? output = null,
		TextWriter? error = null,
		CliResponseFactory? responseFactory = null)
		: base(commonOptions, output, error, responseFactory)
	{
		NodeOptions = nodeOptions ?? throw new ArgumentNullException(nameof(nodeOptions));
		TargetResolver = targetResolver ?? new TargetResolver();
		SessionFactory = sessionFactory ?? new CliAppSessionFactory();
		TreeSnapshotService = treeSnapshotService ?? new TreeSnapshotService();
		NodeSnapshotService = nodeSnapshotService ?? new NodeSnapshotService();
	}

	public override int Invoke(ParseResult parseResult)
	{
		var selector = GetTargetSelector(parseResult);
		var attachOptions = CliAttachOptions.FromParseResult(parseResult, CommonOptions);
		var targetId = parseResult.GetValue(NodeOptions.TargetId);
		if (string.IsNullOrWhiteSpace(targetId))
			return WriteError(parseResult, "node", new CliError("invalid-arguments", "`--target-id` is required."));

		var propertySelection = GetPropertySelection(parseResult.GetValue(NodeOptions.Properties));
		var subtreeDepth = parseResult.GetValue(NodeOptions.SubtreeDepth);
		if (subtreeDepth.HasValue && subtreeDepth.Value < 0)
			return WriteError(parseResult, "node", new CliError("invalid-arguments", "`--subtree-depth` must be zero or greater."));

		var includeSubtree = parseResult.GetValue(NodeOptions.Subtree) || subtreeDepth.HasValue;
		var commandOptions = new NodeCommandOptions(
			selector,
			attachOptions.TimeoutMs,
			attachOptions.AllowInject,
			attachOptions.PipeId,
			targetId,
			propertySelection.OutputProperties,
			parseResult.GetValue(NodeOptions.Ancestors),
			parseResult.GetValue(NodeOptions.Children),
			includeSubtree,
			subtreeDepth);

		try
		{
			using var session = SessionFactory.Attach(selector, attachOptions, TargetResolver);
			var tree = FetchTree(session, attachOptions.TimeoutMs, propertySelection.OutputProperties);
			var resolution = TargetIdService.Resolve(tree.Nodes.Select(x => x.TargetId), targetId, parseResult.GetValue(CommonOptions.UseShortIds));
			if (resolution.Status == TargetIdResolutionStatus.Ambiguous)
				return WriteError(parseResult, "node", new CliError("ambiguous-target", $"TargetId `{targetId}` matched more than one element.", resolution.Matches), session.Target);

			if (resolution.TargetId is null)
				return WriteError(parseResult, "node", new CliError("stale-target", $"TargetId `{targetId}` was not found in the current visual tree.", commandOptions), session.Target);

			var data = NodeSnapshotService.GetNode(
				tree,
				new NodeSnapshotOptions(
					resolution.TargetId,
					parseResult.GetValue(NodeOptions.Ancestors),
					parseResult.GetValue(NodeOptions.Children),
					includeSubtree,
					subtreeDepth ?? int.MaxValue));

			return WriteSuccess(parseResult, "node", session.Target, data);
		}
		catch (TargetResolutionException ex)
		{
			return WriteError(parseResult, "node", new CliError(ex.Code, ex.Message, commandOptions));
		}
		catch (CliAppSessionException ex)
		{
			return WriteError(parseResult, "node", new CliError(ex.Code, ex.Message, commandOptions));
		}
		catch (TimeoutException ex)
		{
			return WriteError(parseResult, "node", new CliError("command-timeout", ex.Message, commandOptions));
		}
		catch (InvalidOperationException ex) when (ex.Message.StartsWith("App has exited.", StringComparison.Ordinal))
		{
			return WriteError(parseResult, "node", new CliError("target-exited", ex.Message, commandOptions));
		}
	}

	private TreeSnapshotResult FetchTree(ICliAppSession session, int timeoutMs, IReadOnlyList<string> propertyNames)
	{
		var command = CliAppSession.CreateCommand(nameof(GetVisualTreeCommand));
		command["AsSnapshot"] = true;
		command["PropNames"] = propertyNames;
		command["TimeoutMs"] = timeoutMs;
		object? response = session.Send(command, timeoutMs);
		if (!VisualTreeResponseReader.TryReadSnapshot(response, propertyNames, out VisualTreeSnapshot snapshot))
			throw new CliAppSessionException("protocol-error", "The target returned an unexpected visual tree response.");

		return TreeSnapshotService.Shape(snapshot, new TreeSnapshotOptions("flat", -1, int.MaxValue, IncludeHidden: true, OutputProperties: propertyNames));
	}

	internal static IReadOnlyList<string> GetNodePropertyNames()
	{
		return TreeCommandHandler.DefaultPropertyNames
			.Concat(new[] { "AutomationProperties.Id", "Uid", "Header" })
			.Distinct(StringComparer.Ordinal)
			.ToArray();
	}

	private static PropertySelection GetPropertySelection(string? rawProperties)
	{
		var value = rawProperties ?? "default";
		if (string.Equals(value, "default", StringComparison.OrdinalIgnoreCase))
			return new PropertySelection(GetNodePropertyNames());
		if (string.Equals(value, "none", StringComparison.OrdinalIgnoreCase))
			return new PropertySelection(Array.Empty<string>());

		return new PropertySelection(TreeCommandHandler.SplitCsv(value));
	}

	private CliNodeOptions NodeOptions { get; }
	private TargetResolver TargetResolver { get; }
	private ICliAppSessionFactory SessionFactory { get; }
	private TreeSnapshotService TreeSnapshotService { get; }
	private NodeSnapshotService NodeSnapshotService { get; }
}

public sealed record NodeCommandOptions(
	TargetSelector Target,
	int TimeoutMs,
	bool AllowInject,
	string? PipeId,
	string TargetId,
	IReadOnlyList<string> Properties,
	bool IncludeAncestors,
	bool IncludeChildren,
	bool IncludeSubtree,
	int? SubtreeDepth);
