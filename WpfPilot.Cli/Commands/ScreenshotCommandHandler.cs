namespace WpfPilot.Cli.Commands;

using System;
using System.Collections.Generic;
using System.CommandLine;
using System.IO;
using System.Linq;
using WpfPilot.Cli.Connection;
using WpfPilot.Cli.Output;
using WpfPilot.Cli.Services;
using WpfPilot.Cli.Targeting;
using WpfPilot.Contracts;
using WpfPilot.Interop;
using WpfPilot.Utility.WpfUtility;

public sealed class ScreenshotCommandHandler : CommandHandlerBase
{
	public ScreenshotCommandHandler(
		CliCommonOptions commonOptions,
		CliScreenshotOptions screenshotOptions,
		TargetResolver? targetResolver = null,
		ICliAppSessionFactory? sessionFactory = null,
		ScreenshotFileService? screenshotFileService = null,
		TextWriter? output = null,
		TextWriter? error = null,
		CliResponseFactory? responseFactory = null)
		: base(commonOptions, output, error, responseFactory)
	{
		ScreenshotOptions = screenshotOptions ?? throw new ArgumentNullException(nameof(screenshotOptions));
		TargetResolver = targetResolver ?? new TargetResolver();
		SessionFactory = sessionFactory ?? new CliAppSessionFactory();
		ScreenshotFileService = screenshotFileService ?? new ScreenshotFileService();
	}

	public override int Invoke(ParseResult parseResult)
	{
		var selector = GetTargetSelector(parseResult);
		var attachOptions = CliAttachOptions.FromParseResult(parseResult, CommonOptions);
		var imageFormat = parseResult.GetValue(ScreenshotOptions.ImageFormat) ?? "png";
		var targetId = parseResult.GetValue(ScreenshotOptions.TargetId);
		var outputPath = parseResult.GetValue(ScreenshotOptions.OutputPath);
		var includeBase64 = parseResult.GetValue(ScreenshotOptions.IncludeBase64);
		var commandOptions = new ScreenshotCommandOptions(selector, attachOptions.TimeoutMs, attachOptions.AllowInject, attachOptions.PipeId, targetId, imageFormat, outputPath, includeBase64);

		return ExecuteWithStandardErrorHandling(parseResult, "screenshot", () =>
		{
			using var session = SessionFactory.Attach(selector, attachOptions, TargetResolver);
			var effectiveTargetId = ResolveTargetId(parseResult, session, attachOptions.TimeoutMs, targetId);
			var command = new ScreenshotCommandRequest(imageFormat, effectiveTargetId, attachOptions.TimeoutMs).ToDictionary();
			var response = session.Send(command, attachOptions.TimeoutMs);
			var staleValue = GetResponseValue(response, ProtocolConstants.Properties.Value)?.ToString();
			if (string.Equals(staleValue, ProtocolConstants.Statuses.StaleElement, StringComparison.Ordinal))
				return WriteError(parseResult, "screenshot", new CliError("stale-target", $"TargetId `{targetId}` was not found in the current visual tree.", commandOptions), session.Target);

			var base64Screenshot = GetResponseValue(response, ProtocolConstants.Properties.Base64Screenshot)?.ToString();
			if (string.IsNullOrEmpty(base64Screenshot))
				return WriteError(parseResult, "screenshot", new CliError("protocol-error", "The target returned an unexpected screenshot response.", commandOptions), session.Target);

			var data = ScreenshotFileService.CreateResult(
				base64Screenshot,
				new ScreenshotFileOptions(effectiveTargetId, imageFormat, outputPath, includeBase64));
			return WriteSuccess(parseResult, "screenshot", session.Target, data);
		}, commandOptions, mapArgumentException: true, mapFileExceptions: true);
	}

	private static object? GetResponseValue(object response, string name)
	{
		if (response is IReadOnlyDictionary<string, object> dictionary &&
			dictionary.TryGetValue(name, out var dictionaryValue))
		{
			return dictionaryValue;
		}

		return PropInfo.GetPropertyValue(response, name);
	}

	private string? ResolveTargetId(ParseResult parseResult, ICliAppSession session, int timeoutMs, string? targetId)
	{
		if (string.IsNullOrWhiteSpace(targetId))
			return targetId;

		var useShortIds = parseResult.GetValue(CommonOptions.UseShortIds);
		if (!useShortIds || !TargetIdService.IsShortIdCandidate(targetId))
			return targetId;

		var snapshot = FetchSnapshot(session, timeoutMs);
		var resolution = TargetIdService.Resolve(snapshot.Nodes.Select(x => x.TargetId), targetId, useShortIds);
		if (resolution.Status == TargetIdResolutionStatus.Ambiguous)
			throw new CliAppSessionException("ambiguous-target", $"TargetId `{targetId}` matched more than one element.");

		return resolution.TargetId ?? targetId;
	}

	private static VisualTreeSnapshot FetchSnapshot(ICliAppSession session, int timeoutMs)
	{
		var propertyNames = new[] { "IsVisible" };
		var command = new GetVisualTreeCommandRequest(propertyNames, AsSnapshot: true, TimeoutMs: timeoutMs).ToDictionary();
		object? response = session.Send(command, timeoutMs);
		if (!VisualTreeResponseReader.TryReadSnapshot(response, propertyNames, out VisualTreeSnapshot snapshot))
			throw new CliAppSessionException("protocol-error", "The target returned an unexpected visual tree response.");

		return snapshot;
	}

	private CliScreenshotOptions ScreenshotOptions { get; }
	private TargetResolver TargetResolver { get; }
	private ICliAppSessionFactory SessionFactory { get; }
	private ScreenshotFileService ScreenshotFileService { get; }
}

public sealed record ScreenshotCommandOptions(
	TargetSelector Target,
	int TimeoutMs,
	bool AllowInject,
	string? PipeId,
	string? TargetId,
	string ImageFormat,
	string? OutputPath,
	bool IncludeBase64);
