using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using OracleTools2026.Presentation;
using WinUI.TableView;

namespace OracleTools2026.UI;

// Funções usadas em x:Bind.
public static class BindingHelpers
{
    public static bool Not(bool value) => !value;

    public static Visibility VisibleWhen(bool value) => value ? Visibility.Visible : Visibility.Collapsed;

    public static Visibility CollapsedWhen(bool value) => value ? Visibility.Collapsed : Visibility.Visible;

    // Texto mais pálido sem cor fixa (funciona nos temas claro e escuro).
    public static double FadedWhen(bool value) => value ? 0.55 : 1.0;

    public static Visibility VisibleWhenNotEmpty(string? value) =>
        string.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible;

    public static TableViewRowDetailsVisibilityMode DetailsWhenSelected(bool value) =>
        value ? TableViewRowDetailsVisibilityMode.VisibleWhenSelected : TableViewRowDetailsVisibilityMode.Collapsed;

    public static InfoBarSeverity Severity(NoticeKind kind) => kind switch
    {
        NoticeKind.Success => InfoBarSeverity.Success,
        NoticeKind.Warning => InfoBarSeverity.Warning,
        NoticeKind.Error => InfoBarSeverity.Error,
        _ => InfoBarSeverity.Informational
    };
}
