namespace WpfPilot.Cli.Tests;

using System;
using System.Collections.Generic;
using System.CommandLine;
using System.IO;
using System.Text.Json;
using NUnit.Framework;
using WpfPilot.Cli.Commands;
using WpfPilot.Cli.Connection;
using WpfPilot.Cli.Output;
using WpfPilot.Cli.Services;
using WpfPilot.Cli.Targeting;

[TestFixture]
public sealed class ScreenshotCommandHandlerTests
{
	private const string OneByOnePngBase64 = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+/p9sAAAAASUVORK5CYII=";

	[Test]
	public void ScreenshotWritesBase64MetadataEnvelope()
	{
		var definition = CliRootCommand.Create();
		var session = new FakeSession(new Dictionary<string, object> { ["Base64Screenshot"] = OneByOnePngBase64 });
		var output = new StringWriter();

		var exitCode = new ScreenshotCommandHandler(
				definition.Options,
				definition.ScreenshotOptions,
				sessionFactory: FakeSessionFactory.Returning(session),
				output: output,
				responseFactory: new CliResponseFactory(() => DateTimeOffset.UnixEpoch))
			.Invoke(Parse(definition.Root, "screenshot --pid 123 --image-format png --base64 --target-id target-1"));

		Assert.AreEqual(0, exitCode);
		Assert.AreEqual("ScreenshotCommand", session.LastCommand!["Kind"]);
		Assert.AreEqual("png", session.LastCommand["Format"]);
		Assert.AreEqual("target-1", session.LastCommand["TargetId"]);

		using var json = JsonDocument.Parse(output.ToString());
		Assert.AreEqual("screenshot", json.RootElement.GetProperty("command").GetString());
		Assert.AreEqual(1, json.RootElement.GetProperty("data").GetProperty("width").GetInt32());
		Assert.AreEqual(1, json.RootElement.GetProperty("data").GetProperty("height").GetInt32());
		Assert.AreEqual(OneByOnePngBase64, json.RootElement.GetProperty("data").GetProperty("base64").GetString());
	}

	[Test]
	public void ScreenshotWritesFileWhenOutputPathIsProvided()
	{
		var tempPath = Path.Combine(Path.GetTempPath(), $"wpfpilot-cli-{Guid.NewGuid()}.png");
		try
		{
			var result = new ScreenshotFileService().CreateResult(
				OneByOnePngBase64,
				new ScreenshotFileOptions(null, "png", tempPath, IncludeBase64: false));

			Assert.AreEqual(Path.GetFullPath(tempPath), result.Path);
			Assert.IsNull(result.Base64);
			Assert.AreEqual(1, result.Width);
			Assert.AreEqual(1, result.Height);
			Assert.True(File.Exists(tempPath));
			Assert.Greater(result.ByteCount, 0);
		}
		finally
		{
			if (File.Exists(tempPath))
				File.Delete(tempPath);
		}
	}

	[Test]
	public void ScreenshotMapsStaleElementResponse()
	{
		var definition = CliRootCommand.Create();
		var output = new StringWriter();

		var exitCode = new ScreenshotCommandHandler(
				definition.Options,
				definition.ScreenshotOptions,
				sessionFactory: FakeSessionFactory.Returning(new FakeSession(new Dictionary<string, object> { ["Value"] = "StaleElement" })),
				output: output,
				responseFactory: new CliResponseFactory(() => DateTimeOffset.UnixEpoch))
			.Invoke(Parse(definition.Root, "screenshot --pid 123 --target-id missing"));

		Assert.AreEqual(8, exitCode);
		using var json = JsonDocument.Parse(output.ToString());
		Assert.AreEqual("stale-target", json.RootElement.GetProperty("error").GetProperty("code").GetString());
	}

	private static ParseResult Parse(RootCommand root, string commandLine)
	{
		var result = root.Parse(commandLine, new ParserConfiguration());
		Assert.IsEmpty(result.Errors);
		return result;
	}

	private sealed class FakeSessionFactory : ICliAppSessionFactory
	{
		private FakeSessionFactory(ICliAppSession session)
		{
			Session = session;
		}

		public static FakeSessionFactory Returning(ICliAppSession session)
		{
			return new FakeSessionFactory(session);
		}

		public ICliAppSession Attach(TargetSelector selector, CliAttachOptions options, TargetResolver targetResolver)
		{
			return Session;
		}

		private ICliAppSession Session { get; }
	}

	private sealed class FakeSession : ICliAppSession
	{
		public FakeSession(object response)
		{
			Response = response;
		}

		public void Dispose()
		{
		}

		public dynamic Send(IReadOnlyDictionary<string, object> command, int timeoutMs)
		{
			LastCommand = command;
			return Response;
		}

		public TargetInfo Target { get; } = new(123, "Example", "Main", "x64", "Example.exe", true);
		public string PipeName { get; } = "wpfpilot-cli-v1-pid-123";
		public dynamic Hello { get; } = new { IsReusable = true };
		public bool IsReusable { get; } = true;
		public IReadOnlyDictionary<string, object>? LastCommand { get; private set; }

		private object Response { get; }
	}
}
