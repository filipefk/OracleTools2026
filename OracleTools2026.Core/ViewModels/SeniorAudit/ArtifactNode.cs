using CommunityToolkit.Mvvm.ComponentModel;
using OracleTools2026.Models.Senior.Audit;

namespace OracleTools2026.ViewModels.SeniorAudit;

// Nó da árvore de artefatos: schema, grupo (Webservices, Tabelas...), módulo, artefato ou porta.
public sealed partial class ArtifactNode : ObservableObject
{
    private readonly List<ArtifactNode> _children = [];

    public ArtifactNode(string text, SeniorArtifact? artifact = null, ArtifactNode? parent = null)
    {
        Text = text;
        Artifact = artifact;
        Parent = parent;
        parent?._children.Add(this);
    }

    public string Text { get; }

    public SeniorArtifact? Artifact { get; }

    public ArtifactNode? Parent { get; }

    public IReadOnlyList<ArtifactNode> Children => _children;

    // Grupos e schemas aparecem em destaque; artefatos que só existem no histórico, esmaecidos.
    public bool IsGroup => Artifact is null;

    [ObservableProperty]
    public partial bool IsExpanded { get; set; }
    public void ExpandAll()
    {
        IsExpanded = Children.Count > 0;
        foreach (var child in _children)
        {
            child.ExpandAll();
        }
    }

    public void ExpandAncestors()
    {
        for (var node = Parent; node is not null; node = node.Parent)
        {
            node.IsExpanded = true;
        }
    }

    public IEnumerable<ArtifactNode> Descendants() => _children.SelectMany(c => c.Descendants().Prepend(c));

    public override string ToString() => Text;
}
