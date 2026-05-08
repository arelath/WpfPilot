namespace WpfPilot.AppDriverPayload.Streaming;

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using WpfPilot.Interop;
using WpfPilot.Utility;
using WpfPilot.Utility.WpfUtility.Tree;

internal sealed class VisualTreeStreamSubscription : StreamSubscription
{
	public VisualTreeStreamSubscription(
		string subscriptionId,
		string kind,
		string? connectionId,
		int intervalMs,
		IEnumerable<string> propertyNames,
		Func<object, bool>? tryWrite)
		: base(subscriptionId, kind, connectionId, intervalMs, tryWrite)
	{
		PropertyNames = new HashSet<string>(propertyNames ?? new string[0]);
	}

	protected override object? Produce(CancellationToken token)
	{
		VisualTreeSnapshot? snapshot = null;
		var result = ThreadUtility.RunOnUIThread(rootObject =>
		{
			token.ThrowIfCancellationRequested();
			var treeService = new TreeService(PropertyNames);
			treeService.Construct(rootObject, null, omitChildren: false);
			snapshot = VisualTreeSnapshot.FromNodes(treeService.AllNodes, PropertyNames);
			return Task.FromResult(true);
		});

		if (result == ThreadUtility.UIThreadRunResult.Unable)
			throw new InvalidOperationException("Unable to inspect the target UI thread.");

		return new
		{
			IsDelta = false,
			Snapshot = snapshot,
		};
	}

	private HashSet<string> PropertyNames { get; }
}
