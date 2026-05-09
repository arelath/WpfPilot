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

public sealed class PropsCommandHandler : CommandHandlerBase
{
	public PropsCommandHandler(
		CliCommonOptions commonOptions,
		CliPropsOptions propsOptions,
		TargetResolver? targetResolver = null,
		ICliAppSessionFactory? sessionFactory = null,
		TreeSnapshotService? treeSnapshotService = null,
		TextWriter? output = null,
		TextWriter? error = null,
		CliResponseFactory? responseFactory = null)
		: base(commonOptions, output, error, responseFactory)
	{
		PropsOptions = propsOptions ?? throw new ArgumentNullException(nameof(propsOptions));
		TargetResolver = targetResolver ?? new TargetResolver();
		SessionFactory = sessionFactory ?? new CliAppSessionFactory();
		TreeSnapshotService = treeSnapshotService ?? new TreeSnapshotService();
	}

	public override int Invoke(ParseResult parseResult)
	{
		var selector = GetTargetSelector(parseResult);
		var attachOptions = CliAttachOptions.FromParseResult(parseResult, CommonOptions);
		var targetId = parseResult.GetValue(PropsOptions.TargetId);
		var propertyNames = GetPropertyNames(parseResult);
		if (string.IsNullOrWhiteSpace(targetId))
			return WriteError(parseResult, "props", new CliError("invalid-arguments", "`--target-id` is required."));

		var commandOptions = new PropsCommandOptions(selector, attachOptions.TimeoutMs, attachOptions.AllowInject, attachOptions.PipeId, targetId, propertyNames);

		try
		{
			using var session = SessionFactory.Attach(selector, attachOptions, TargetResolver);
			var tree = FetchTree(session, attachOptions.TimeoutMs, propertyNames);
			var resolution = TargetIdService.Resolve(tree.Nodes.Select(x => x.TargetId), targetId, parseResult.GetValue(CommonOptions.UseShortIds));
			if (resolution.Status == TargetIdResolutionStatus.Ambiguous)
				return WriteError(parseResult, "props", new CliError("ambiguous-target", $"TargetId `{targetId}` matched more than one element.", resolution.Matches), session.Target);

			if (resolution.TargetId is null)
				return WriteError(parseResult, "props", new CliError("stale-target", $"TargetId `{targetId}` was not found in the current visual tree.", commandOptions), session.Target);

			var node = tree.Nodes.First(x => x.TargetId == resolution.TargetId);

			var properties = propertyNames
				.Where(node.Properties.ContainsKey)
				.ToDictionary(x => x, x => node.Properties[x], StringComparer.Ordinal);
			var missing = propertyNames.Where(x => !node.Properties.ContainsKey(x)).ToArray();

			return WriteSuccess(parseResult, "props", session.Target, new
			{
				targetId = resolution.TargetId,
				properties,
				missingProperties = missing,
			});
		}
		catch (TargetResolutionException ex)
		{
			return WriteError(parseResult, "props", new CliError(ex.Code, ex.Message, commandOptions));
		}
		catch (CliAppSessionException ex)
		{
			return WriteError(parseResult, "props", new CliError(ex.Code, ex.Message, commandOptions));
		}
		catch (TimeoutException ex)
		{
			return WriteError(parseResult, "props", new CliError("command-timeout", ex.Message, commandOptions));
		}
		catch (InvalidOperationException ex) when (ex.Message.StartsWith("App has exited.", StringComparison.Ordinal))
		{
			return WriteError(parseResult, "props", new CliError("target-exited", ex.Message, commandOptions));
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

		return TreeSnapshotService.Shape(snapshot, new TreeSnapshotOptions("flat", -1, int.MaxValue, IncludeHidden: true));
	}

	private IReadOnlyList<string> GetPropertyNames(ParseResult parseResult)
	{
		return (parseResult.GetValue(PropsOptions.Properties) ?? string.Join(",", TreeCommandHandler.DefaultPropertyNames))
			.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
			.Select(x => x.Trim())
			.Where(x => x.Length != 0)
			.Distinct(StringComparer.Ordinal)
			.ToArray();
	}

	private CliPropsOptions PropsOptions { get; }
	private TargetResolver TargetResolver { get; }
	private ICliAppSessionFactory SessionFactory { get; }
	private TreeSnapshotService TreeSnapshotService { get; }
}

public sealed record PropsCommandOptions(
	TargetSelector Target,
	int TimeoutMs,
	bool AllowInject,
	string? PipeId,
	string TargetId,
	IReadOnlyList<string> Properties);
