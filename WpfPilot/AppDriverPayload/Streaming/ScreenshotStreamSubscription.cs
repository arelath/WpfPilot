namespace WpfPilot.AppDriverPayload.Streaming;

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using WpfPilot.AppDriverPayload.Commands;
using WpfPilot.Utility;
using WpfPilot.Utility.WpfUtility.Tree;

internal sealed class ScreenshotStreamSubscription : StreamSubscription
{
	public ScreenshotStreamSubscription(
		string subscriptionId,
		string kind,
		string? connectionId,
		int intervalMs,
		string format,
		string? targetId,
		Func<object, bool>? tryWrite)
		: base(subscriptionId, kind, connectionId, intervalMs, tryWrite)
	{
		Format = string.IsNullOrWhiteSpace(format) ? "png" : format;
		TargetId = string.IsNullOrWhiteSpace(targetId) ? null : targetId;
	}

	protected override object? Produce(CancellationToken token)
	{
		string? base64Screenshot = null;
		var result = ThreadUtility.RunOnUIThread(rootObject =>
		{
			token.ThrowIfCancellationRequested();
			var treeService = new TreeService(new HashSet<string>());
			treeService.Construct(rootObject, null, omitChildren: false);
			base64Screenshot = ScreenshotCommand.CaptureBase64Screenshot(TargetId, Format, treeService.RootTreeItem);
			return Task.FromResult(true);
		});

		if (result == ThreadUtility.UIThreadRunResult.Unable)
			throw new InvalidOperationException("Unable to capture the target UI thread.");

		return new
		{
			Format,
			TargetId,
			Base64Screenshot = base64Screenshot,
			ByteCount = string.IsNullOrEmpty(base64Screenshot) ? 0 : Convert.FromBase64String(base64Screenshot).Length,
		};
	}

	private string Format { get; }
	private string? TargetId { get; }
}
