using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using OracleTools2026.Models.Git;
using OracleTools2026.ViewModels.SeniorAudit;

namespace OracleTools2026.UI;

// Escolhe o modelo da linha do diff pelo tipo (cada modelo tem a sua cor de fundo por ThemeResource).
public sealed partial class DiffLineTemplateSelector : DataTemplateSelector
{
    public DataTemplate? AddedTemplate { get; set; }

    public DataTemplate? RemovedTemplate { get; set; }

    public DataTemplate? HunkTemplate { get; set; }

    public DataTemplate? FileTemplate { get; set; }

    public DataTemplate? InfoTemplate { get; set; }

    public DataTemplate? ContextTemplate { get; set; }

    protected override DataTemplate SelectTemplateCore(object item) => ((item as DiffLineItem)?.Kind switch
    {
        DiffLineKind.Added => AddedTemplate,
        DiffLineKind.Removed => RemovedTemplate,
        DiffLineKind.Hunk => HunkTemplate,
        DiffLineKind.File => FileTemplate,
        DiffLineKind.Info => InfoTemplate,
        _ => ContextTemplate
    } ?? ContextTemplate)!;

    protected override DataTemplate SelectTemplateCore(object item, DependencyObject container) => SelectTemplateCore(item);
}
