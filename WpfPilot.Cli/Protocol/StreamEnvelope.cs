namespace WpfPilot.Cli.Protocol;

public sealed record StreamEnvelope(string StreamKind, object Message);
