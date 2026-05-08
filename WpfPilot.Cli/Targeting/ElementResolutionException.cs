namespace WpfPilot.Cli.Targeting;

using System;
using System.Collections.Generic;
using WpfPilot.Cli.Services;

public sealed class ElementResolutionException : Exception
{
	public ElementResolutionException(string code, string message, IReadOnlyList<TreeNodeResult>? candidates = null)
		: base(message)
	{
		Code = code;
		Candidates = candidates ?? Array.Empty<TreeNodeResult>();
	}

	public string Code { get; }
	public IReadOnlyList<TreeNodeResult> Candidates { get; }
}
