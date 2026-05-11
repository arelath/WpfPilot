namespace WpfPilot.Interop;

using System.Collections.Generic;

public sealed class VisualTreeNodeDto
{
	public VisualTreeNodeDto()
	{
		TargetId = string.Empty;
		TypeName = string.Empty;
		Framework = string.Empty;
		ChildIds = new List<string>();
		Properties = new Dictionary<string, object?>();
	}

	public VisualTreeNodeDto(
		string targetId,
		string typeName,
		string? parentId,
		IEnumerable<string> childIds,
		IDictionary<string, object?> properties,
		string? framework = null)
	{
		TargetId = targetId;
		TypeName = typeName;
		Framework = framework ?? string.Empty;
		ParentId = parentId;
		ChildIds = new List<string>(childIds);
		Properties = new Dictionary<string, object?>(properties);
	}

	public string TargetId { get; set; }
	public string TypeName { get; set; }
	public string Framework { get; set; }
	public string? ParentId { get; set; }
	public List<string> ChildIds { get; set; }
	public Dictionary<string, object?> Properties { get; set; }
}
