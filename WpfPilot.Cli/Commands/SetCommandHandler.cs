namespace WpfPilot.Cli.Commands;

using System;
using System.CommandLine;
using System.IO;
using System.Text.Json;
using WpfPilot.AppDriverPayload.Commands;
using WpfPilot.Cli.Connection;
using WpfPilot.Cli.Output;
using WpfPilot.Cli.Services;
using WpfPilot.Cli.Targeting;

public sealed class SetCommandHandler : CommandHandlerBase
{
	public SetCommandHandler(CliCommonOptions commonOptions, CliSetOptions setOptions, TargetResolver? targetResolver = null, ICliAppSessionFactory? sessionFactory = null, TextWriter? output = null, TextWriter? error = null, CliResponseFactory? responseFactory = null)
		: base(commonOptions, output, error, responseFactory)
	{
		SetOptions = setOptions;
		TargetResolver = targetResolver ?? new TargetResolver();
		SessionFactory = sessionFactory ?? new CliAppSessionFactory();
	}

	public override int Invoke(ParseResult parseResult)
	{
		var property = parseResult.GetValue(SetOptions.Property);
		var value = parseResult.GetValue(SetOptions.Value);
		if (string.IsNullOrWhiteSpace(property))
			return WriteError(parseResult, "set", new CliError("invalid-arguments", "`--property` is required."));

		try
		{
			new ActionGate().EnsureAllowed(new ActionGateOptions(parseResult.GetValue(CommonOptions.AllowActions), parseResult.GetValue(CommonOptions.AllowArbitraryInvoke), false));
			var attach = CliAttachOptions.FromParseResult(parseResult, CommonOptions);
			using var session = SessionFactory.Attach(GetTargetSelector(parseResult), attach, TargetResolver);
			var target = ActionSupport.ResolveRequiredTarget(session, attach.TimeoutMs, parseResult, SetOptions.Selector, parseResult.GetValue(CommonOptions.UseShortIds));
			var command = CliAppSession.CreateCommand(nameof(SetPropertyCommand));
			command["TargetId"] = target.TargetId;
			command["PropertyName"] = property;
			command["PropertyValue"] = ParseScalarValue(value);
			command["TimeoutMs"] = attach.TimeoutMs;
			var result = session.Send(command, attach.TimeoutMs);
			var after = parseResult.GetValue(CommonOptions.After) ?? "none";
			var afterSnapshot = ActionSupport.CreateAfterSnapshot(session, attach.TimeoutMs, after, target.TargetId);
			return WriteSuccess(parseResult, "set", session.Target, new ActionCommandResult("set", target, result, after, afterSnapshot));
		}
		catch (ArgumentException ex)
		{
			return WriteError(parseResult, "set", new CliError("invalid-arguments", ex.Message));
		}
		catch (ActionGateException ex)
		{
			return WriteError(parseResult, "set", new CliError(ex.Code, ex.Message));
		}
		catch (ElementResolutionException ex)
		{
			return WriteError(parseResult, "set", new CliError(ex.Code, ex.Message, ex.Candidates));
		}
		catch (TargetResolutionException ex)
		{
			return WriteError(parseResult, "set", new CliError(ex.Code, ex.Message));
		}
		catch (CliAppSessionException ex)
		{
			return WriteError(parseResult, "set", new CliError(ex.Code, ex.Message));
		}
		catch (TimeoutException ex)
		{
			return WriteError(parseResult, "set", new CliError("command-timeout", ex.Message));
		}
		catch (InvalidOperationException ex) when (ex.Message.StartsWith("App has exited.", StringComparison.Ordinal))
		{
			return WriteError(parseResult, "set", new CliError("target-exited", ex.Message));
		}
	}

	private static object ParseScalarValue(string? value)
	{
		if (value is null)
			return string.Empty;

		try
		{
			using var document = JsonDocument.Parse(value);
			return document.RootElement.ValueKind switch
			{
				JsonValueKind.String => document.RootElement.GetString() ?? string.Empty,
				JsonValueKind.True => true,
				JsonValueKind.False => false,
				JsonValueKind.Null => string.Empty,
				JsonValueKind.Number when document.RootElement.TryGetInt32(out var intValue) => intValue,
				JsonValueKind.Number when document.RootElement.TryGetInt64(out var longValue) => longValue,
				JsonValueKind.Number when document.RootElement.TryGetDouble(out var doubleValue) => doubleValue,
				_ => value,
			};
		}
		catch (JsonException)
		{
			return value;
		}
	}

	private CliSetOptions SetOptions { get; }
	private TargetResolver TargetResolver { get; }
	private ICliAppSessionFactory SessionFactory { get; }
	private ActionCommandSupport ActionSupport { get; } = new ActionCommandSupport();
}

public sealed record SetCommandOptions(TargetSelector Target, int TimeoutMs);
