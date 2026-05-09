namespace WpfPilot.Cli.Services;

using System;
using System.Collections.Generic;
using System.Linq;

public static class TargetIdService
{
	public const int ShortIdLength = 8;

	public static string ToDisplayId(string targetId, bool useShortIds)
	{
		if (!useShortIds || !Guid.TryParse(targetId, out _) || targetId.Length < ShortIdLength)
			return targetId;

		return targetId.Substring(targetId.Length - ShortIdLength, ShortIdLength);
	}

	public static TargetIdResolution Resolve(IEnumerable<string> targetIds, string requestedTargetId, bool useShortIds)
	{
		_ = targetIds ?? throw new ArgumentNullException(nameof(targetIds));

		var ids = targetIds
			.Where(x => !string.IsNullOrWhiteSpace(x))
			.Distinct(StringComparer.Ordinal)
			.ToArray();
		var requestedIsGuid = Guid.TryParse(requestedTargetId, out _);
		var exact = ids.FirstOrDefault(x =>
			string.Equals(x, requestedTargetId, StringComparison.Ordinal) ||
			(requestedIsGuid && Guid.TryParse(x, out _) && string.Equals(x, requestedTargetId, StringComparison.OrdinalIgnoreCase)));
		if (exact is not null)
			return new TargetIdResolution(TargetIdResolutionStatus.Resolved, exact, Array.Empty<string>());

		if (!useShortIds || !IsShortIdCandidate(requestedTargetId))
			return new TargetIdResolution(TargetIdResolutionStatus.Missing, null, Array.Empty<string>());

		var matches = ids
			.Where(x => Guid.TryParse(x, out _) && x.EndsWith(requestedTargetId, StringComparison.OrdinalIgnoreCase))
			.ToArray();

		return matches.Length switch
		{
			0 => new TargetIdResolution(TargetIdResolutionStatus.Missing, null, matches),
			1 => new TargetIdResolution(TargetIdResolutionStatus.Resolved, matches[0], matches),
			_ => new TargetIdResolution(TargetIdResolutionStatus.Ambiguous, null, matches),
		};
	}

	public static bool IsShortIdCandidate(string? value)
	{
		return value is { Length: ShortIdLength } && value.All(IsHexDigit);
	}

	private static bool IsHexDigit(char value)
	{
		return value is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F';
	}
}

public sealed record TargetIdResolution(
	TargetIdResolutionStatus Status,
	string? TargetId,
	IReadOnlyList<string> Matches);

public enum TargetIdResolutionStatus
{
	Resolved,
	Missing,
	Ambiguous,
}
