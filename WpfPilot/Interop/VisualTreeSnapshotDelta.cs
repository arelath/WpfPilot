namespace WpfPilot.Interop;

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

public sealed class VisualTreeSnapshotDelta
{
	public VisualTreeSnapshotDelta()
	{
		Added = new List<VisualTreeNodeDto>();
		Changed = new List<VisualTreeNodeDto>();
		RemovedTargetIds = new List<string>();
		RequestedProperties = new List<string>();
		Metadata = new Dictionary<string, object?>();
	}

	public VisualTreeSnapshotDelta(
		IEnumerable<VisualTreeNodeDto> added,
		IEnumerable<VisualTreeNodeDto> changed,
		IEnumerable<string> removedTargetIds,
		IEnumerable<string> requestedProperties,
		IDictionary<string, object?> metadata)
	{
		Added = new List<VisualTreeNodeDto>(added);
		Changed = new List<VisualTreeNodeDto>(changed);
		RemovedTargetIds = new List<string>(removedTargetIds);
		RequestedProperties = new List<string>(requestedProperties);
		Metadata = new Dictionary<string, object?>(metadata);
	}

	public bool IsDelta => true;
	public bool HasChanges => Added.Count != 0 || Changed.Count != 0 || RemovedTargetIds.Count != 0;
	public List<VisualTreeNodeDto> Added { get; set; }
	public List<VisualTreeNodeDto> Changed { get; set; }
	public List<string> RemovedTargetIds { get; set; }
	public List<string> RequestedProperties { get; set; }
	public Dictionary<string, object?> Metadata { get; set; }

	public static VisualTreeSnapshotDelta FromSnapshots(VisualTreeSnapshot previous, VisualTreeSnapshot current)
	{
		_ = previous ?? throw new ArgumentNullException(nameof(previous));
		_ = current ?? throw new ArgumentNullException(nameof(current));

		var previousById = previous.Nodes.ToDictionary(x => x.TargetId, StringComparer.Ordinal);
		var currentById = current.Nodes.ToDictionary(x => x.TargetId, StringComparer.Ordinal);

		var added = current.Nodes
			.Where(x => !previousById.ContainsKey(x.TargetId))
			.ToArray();
		var changed = current.Nodes
			.Where(x => previousById.TryGetValue(x.TargetId, out var previousNode) && !NodesEqual(previousNode, x))
			.ToArray();
		var removedTargetIds = previous.Nodes
			.Where(x => !currentById.ContainsKey(x.TargetId))
			.Select(x => x.TargetId)
			.ToArray();

		return new VisualTreeSnapshotDelta(
			added,
			changed,
			removedTargetIds,
			current.RequestedProperties,
			new Dictionary<string, object?>
			{
				["previousNodeCount"] = previous.Nodes.Count,
				["currentNodeCount"] = current.Nodes.Count,
				["addedCount"] = added.Length,
				["changedCount"] = changed.Length,
				["removedCount"] = removedTargetIds.Length,
				["generatedUtc"] = DateTimeOffset.UtcNow,
			});
	}

	private static bool NodesEqual(VisualTreeNodeDto left, VisualTreeNodeDto right)
	{
		return string.Equals(left.TargetId, right.TargetId, StringComparison.Ordinal) &&
			string.Equals(left.TypeName, right.TypeName, StringComparison.Ordinal) &&
			string.Equals(left.Framework, right.Framework, StringComparison.Ordinal) &&
			string.Equals(left.ParentId, right.ParentId, StringComparison.Ordinal) &&
			left.ChildIds.SequenceEqual(right.ChildIds, StringComparer.Ordinal) &&
			PropertiesEqual(left.Properties, right.Properties);
	}

	private static bool PropertiesEqual(
		IReadOnlyDictionary<string, object?> left,
		IReadOnlyDictionary<string, object?> right)
	{
		if (left.Count != right.Count)
			return false;

		foreach (var item in left)
		{
			if (!right.TryGetValue(item.Key, out var rightValue))
				return false;

			if (!PropertyValuesEqual(item.Value, rightValue))
				return false;
		}

		return true;
	}

	private static bool PropertyValuesEqual(object? left, object? right)
	{
		if (ReferenceEquals(left, right))
			return true;

		if (left is null || right is null)
			return false;

		if (left is string || right is string)
			return left.Equals(right);

		if (left is IEnumerable leftEnumerable && right is IEnumerable rightEnumerable)
			return EnumerableEqual(leftEnumerable.Cast<object?>(), rightEnumerable.Cast<object?>());

		return left.Equals(right);
	}

	private static bool EnumerableEqual(IEnumerable<object?> left, IEnumerable<object?> right)
	{
		using var leftEnumerator = left.GetEnumerator();
		using var rightEnumerator = right.GetEnumerator();

		while (true)
		{
			var leftHasValue = leftEnumerator.MoveNext();
			var rightHasValue = rightEnumerator.MoveNext();
			if (leftHasValue != rightHasValue)
				return false;

			if (!leftHasValue)
				return true;

			if (!PropertyValuesEqual(leftEnumerator.Current, rightEnumerator.Current))
				return false;
		}
	}
}
