namespace WpfPilot.Cli.Targeting;

using System.Collections.Generic;

public sealed record ElementSelector(
	string? TargetId = null,
	string? Type = null,
	string? TypeContains = null,
	string? Name = null,
	string? AutomationId = null,
	string? Text = null,
	IReadOnlyDictionary<string, string>? PropertyEquals = null,
	IReadOnlyDictionary<string, string>? PropertyContains = null,
	IReadOnlyDictionary<string, string>? PropertyRegex = null,
	bool CaseSensitive = false,
	bool First = false,
	int? Index = null,
	bool RequireVisible = false,
	bool RequireEnabled = false);
