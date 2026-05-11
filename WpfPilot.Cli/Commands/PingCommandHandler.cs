namespace WpfPilot.Cli.Commands;

using System;
using System.CommandLine;
using System.IO;
using WpfPilot.Cli.Connection;
using WpfPilot.Cli.Output;
using WpfPilot.Cli.Targeting;
using WpfPilot.Contracts;

public sealed class PingCommandHandler : CommandHandlerBase
{
	public PingCommandHandler(
		CliCommonOptions commonOptions,
		TargetResolver? targetResolver = null,
		ICliAppSessionFactory? sessionFactory = null,
		TextWriter? output = null,
		TextWriter? error = null,
		CliResponseFactory? responseFactory = null)
		: base(commonOptions, output, error, responseFactory)
	{
		TargetResolver = targetResolver ?? new TargetResolver();
		SessionFactory = sessionFactory ?? new CliAppSessionFactory();
	}

	public override int Invoke(ParseResult parseResult)
	{
		var selector = GetTargetSelector(parseResult);
		var attachOptions = CliAttachOptions.FromParseResult(parseResult, CommonOptions);
		var commandOptions = new PingCommandOptions(selector, attachOptions.TimeoutMs, attachOptions.AllowInject, attachOptions.PipeId);

		return ExecuteWithStandardErrorHandling(parseResult, "ping", () =>
		{
			using var session = SessionFactory.Attach(selector, attachOptions, TargetResolver);
			var data = session.Send(new PingCommandRequest(attachOptions.TimeoutMs).ToDictionary(), attachOptions.TimeoutMs);
			return WriteSuccess(parseResult, "ping", session.Target, data);
		}, commandOptions);
	}

	private TargetResolver TargetResolver { get; }
	private ICliAppSessionFactory SessionFactory { get; }
}

public sealed record PingCommandOptions(TargetSelector Target, int TimeoutMs, bool AllowInject, string? PipeId);
