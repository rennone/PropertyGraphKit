namespace PropertyGraphKit.Core.PropertyData;

public abstract class PropertyDataBase
{
    protected PropertyDataBase(NodeId id)
    {
        Id = id;
    }

    public NodeId Id { get; }
    public abstract PropertyKind Kind { get; }
    public PropertyDataComposite? Parent { get; internal set; }
    public string? NameInParent { get; internal set; }
    public bool IsOverrideSelf { get; private set; }

    internal void SetOverrideSelf(bool value) => IsOverrideSelf = value;

    public string GetPathFromRoot()
    {
        var segments = new Stack<string>();
        PropertyDataBase? current = this;
        while (current is not null)
        {
            if (current.Parent is PropertyDataArray)
            {
                var index = current.Parent.LocalElements.IndexOf(current);
                if (index >= 0)
                {
                    segments.Push($"[{index}]");
                }
            }
            else if (current.NameInParent is not null)
            {
                segments.Push(current.NameInParent);
            }

            current = current.Parent;
        }

        var path = string.Empty;
        foreach (var seg in segments)
        {
            if (seg.StartsWith('['))
            {
                path += seg;
            }
            else
            {
                path = string.IsNullOrEmpty(path) ? seg : $"{path}.{seg}";
            }
        }

        return path;
    }
}
