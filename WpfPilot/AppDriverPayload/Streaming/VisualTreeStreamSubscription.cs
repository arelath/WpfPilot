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
		EmitDeltas = string.Equals(kind, "visual-tree-delta", StringComparison.Ordinal);
	}

	protected override object? Produce(CancellationToken token)
	{
		VisualTreeSnapshot? snapshot = null;
		var result = ThreadUtility.RunOnUIThread(rootObject =>
		{
			token.ThrowIfCancellationRequested();
			using var treeService = new TreeService(PropertyNames);
			treeService.Construct(rootObject, null, omitChildren: false);
			snapshot = VisualTreeSnapshot.FromNodes(treeService.AllNodes, PropertyNames);
			return Task.FromResult(true);
		});

		if (result == ThreadUtility.UIThreadRunResult.Unable)
			throw new InvalidOperationException("Unable to inspect the target UI thread.");

		if (snapshot is null)
			throw new InvalidOperationException("Unable to capture a visual tree snapshot.");

		if (EmitDeltas && PreviousSnapshot is not null)
		{
			var delta = VisualTreeSnapshotDelta.FromSnapshots(PreviousSnapshot, snapshot);
			PreviousSnapshot = snapshot;
			return delta;
		}

		PreviousSnapshot = snapshot;
		return new
		{
			IsDelta = false,
			Snapshot = snapshot,
		};
	}

	private HashSet<string> PropertyNames { get; }
	private bool EmitDeltas { get; }
	private VisualTreeSnapshot? PreviousSnapshot { get; set; }
}
