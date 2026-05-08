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

public sealed class TreeCommandHandler : CommandHandlerBase
{
	public static readonly IReadOnlyList<string> DefaultPropertyNames = new[]
	{
		"Name",
		"AutomationProperties.Name",
		"AutomationProperties.AutomationId",
		"Text",
		"Content",
		"IsVisible",
		"IsEnabled",
	};

	public TreeCommandHandler(
		CliCommonOptions commonOptions,
		CliTreeOptions treeOptions,
		TargetResolver? targetResolver = null,
		ICliAppSessionFactory? sessionFactory = null,
		TreeSnapshotService? treeSnapshotService = null,
		TextWriter? output = null,
		TextWriter? error = null,
		CliResponseFactory? responseFactory = null)
		: base(commonOptions, output, error, responseFactory)
	{
		TreeOptions = treeOptions ?? throw new ArgumentNullException(nameof(treeOptions));
		TargetResolver = targetResolver ?? new TargetResolver();
		SessionFactory = sessionFactory ?? new CliAppSessionFactory();
		TreeSnapshotService = treeSnapshotService ?? new TreeSnapshotService();
	}

	public override int Invoke(ParseResult parseResult)
	{
		var selector = GetTargetSelector(parseResult);
		var attachOptions = CliAttachOptions.FromParseResult(parseResult, CommonOptions);
		var treeOptions = CreateTreeOptions(parseResult);
		var propertyNames = GetPropertyNames(parseResult);
		var commandOptions = new TreeCommandOptions(
			selector,
			attachOptions.TimeoutMs,
			attachOptions.AllowInject,
			attachOptions.PipeId,
			treeOptions.Shape,
			treeOptions.MaxDepth,
			treeOptions.Limit,
			treeOptions.IncludeHidden,
			propertyNames);

		try
		{
			using var session = SessionFactory.Attach(selector, attachOptions, TargetResolver);
			var command = CliAppSession.CreateCommand(nameof(GetVisualTreeCommand));
			command["AsSnapshot"] = true;
			command["PropNames"] = propertyNames;
			command["TimeoutMs"] = attachOptions.TimeoutMs;
			var response = session.Send(command, attachOptions.TimeoutMs);

			if (response is not VisualTreeSnapshot snapshot)
				return WriteError(parseResult, "tree", new CliError("protocol-error", "The target returned an unexpected visual tree response.", commandOptions), session.Target);

			var data = TreeSnapshotService.Shape(snapshot, treeOptions);
			return WriteSuccess(parseResult, "tree", session.Target, data);
		}
		catch (TargetResolutionException ex)
		{
			return WriteError(parseResult, "tree", new CliError(ex.Code, ex.Message, commandOptions));
		}
		catch (CliAppSessionException ex)
		{
			return WriteError(parseResult, "tree", new CliError(ex.Code, ex.Message, commandOptions));
		}
		catch (TimeoutException ex)
		{
			return WriteError(parseResult, "tree", new CliError("command-timeout", ex.Message, commandOptions));
		}
		catch (InvalidOperationException ex) when (ex.Message.StartsWith("App has exited.", StringComparison.Ordinal))
		{
			return WriteError(parseResult, "tree", new CliError("target-exited", ex.Message, commandOptions));
		}
	}

	private TreeSnapshotOptions CreateTreeOptions(ParseResult parseResult)
	{
		return new TreeSnapshotOptions(
			parseResult.GetValue(TreeOptions.Shape) ?? "flat",
			parseResult.GetValue(TreeOptions.MaxDepth),
			parseResult.GetValue(TreeOptions.Limit),
			parseResult.GetValue(TreeOptions.IncludeHidden));
	}

	private IReadOnlyList<string> GetPropertyNames(ParseResult parseResult)
	{
		var parsedProperties = (parseResult.GetValue(TreeOptions.Properties) ?? string.Join(",", DefaultPropertyNames))
			.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
			.Select(x => x.Trim())
			.Where(x => x.Length != 0)
			.ToList();

		if (!parseResult.GetValue(TreeOptions.IncludeHidden) && !parsedProperties.Contains("IsVisible", StringComparer.Ordinal))
			parsedProperties.Add("IsVisible");

		return parsedProperties
			.Distinct(StringComparer.Ordinal)
			.ToArray();
	}

	private CliTreeOptions TreeOptions { get; }
	private TargetResolver TargetResolver { get; }
	private ICliAppSessionFactory SessionFactory { get; }
	private TreeSnapshotService TreeSnapshotService { get; }
}

public sealed record TreeCommandOptions(
	TargetSelector Target,
	int TimeoutMs,
	bool AllowInject,
	string? PipeId,
	string Shape,
	int MaxDepth,
	int Limit,
	bool IncludeHidden,
	IReadOnlyList<string> Properties);
