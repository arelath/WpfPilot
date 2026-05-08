namespace WpfPilot.Cli.Commands;

using System;
using System.Collections.Generic;
using System.CommandLine;
using System.IO;
using WpfPilot.AppDriverPayload.Commands;
using WpfPilot.Cli.Connection;
using WpfPilot.Cli.Output;
using WpfPilot.Cli.Services;
using WpfPilot.Cli.Targeting;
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

		try
		{
			using var session = SessionFactory.Attach(selector, attachOptions, TargetResolver);
			var command = CliAppSession.CreateCommand(nameof(ScreenshotCommand));
			command["Format"] = imageFormat;
			command["TimeoutMs"] = attachOptions.TimeoutMs;
			if (!string.IsNullOrWhiteSpace(targetId))
				command["TargetId"] = targetId;

			var response = session.Send(command, attachOptions.TimeoutMs);
			var staleValue = GetResponseValue(response, "Value")?.ToString();
			if (string.Equals(staleValue, "StaleElement", StringComparison.Ordinal))
				return WriteError(parseResult, "screenshot", new CliError("stale-target", $"TargetId `{targetId}` was not found in the current visual tree.", commandOptions), session.Target);

			var base64Screenshot = GetResponseValue(response, "Base64Screenshot")?.ToString();
			if (string.IsNullOrEmpty(base64Screenshot))
				return WriteError(parseResult, "screenshot", new CliError("protocol-error", "The target returned an unexpected screenshot response.", commandOptions), session.Target);

			var data = ScreenshotFileService.CreateResult(
				base64Screenshot,
				new ScreenshotFileOptions(targetId, imageFormat, outputPath, includeBase64));
			return WriteSuccess(parseResult, "screenshot", session.Target, data);
		}
		catch (ArgumentException ex)
		{
			return WriteError(parseResult, "screenshot", new CliError("invalid-arguments", ex.Message, commandOptions));
		}
		catch (IOException ex)
		{
			return WriteError(parseResult, "screenshot", new CliError("invalid-arguments", ex.Message, commandOptions));
		}
		catch (UnauthorizedAccessException ex)
		{
			return WriteError(parseResult, "screenshot", new CliError("invalid-arguments", ex.Message, commandOptions));
		}
		catch (TargetResolutionException ex)
		{
			return WriteError(parseResult, "screenshot", new CliError(ex.Code, ex.Message, commandOptions));
		}
		catch (CliAppSessionException ex)
		{
			return WriteError(parseResult, "screenshot", new CliError(ex.Code, ex.Message, commandOptions));
		}
		catch (TimeoutException ex)
		{
			return WriteError(parseResult, "screenshot", new CliError("command-timeout", ex.Message, commandOptions));
		}
		catch (InvalidOperationException ex) when (ex.Message.StartsWith("App has exited.", StringComparison.Ordinal))
		{
			return WriteError(parseResult, "screenshot", new CliError("target-exited", ex.Message, commandOptions));
		}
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
