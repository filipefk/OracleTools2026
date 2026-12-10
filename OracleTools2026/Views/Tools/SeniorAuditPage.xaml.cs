using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using OracleTools2026.UI;
using OracleTools2026.ViewModels;
using OracleTools2026.ViewModels.SeniorAudit;
using Windows.System;
using Windows.UI.Text;
using WinUI.TableView;

namespace OracleTools2026.Views.Tools;

public sealed partial class SeniorAuditPage : ToolPage
{
    public SeniorAuditPage()
    {
        ViewModel = App.GetService<SeniorAuditViewModel>();
        InitializeComponent();

        TableViewHelper.Attach(ChangesTable, ViewModel.Changes);
        TableViewHelper.Attach(ExtractionCommitsTable, ViewModel.ExtractionCommits);
        TableViewHelper.Attach(ContentTable, ViewModel.ContentMatches);
        TableViewHelper.Attach(ArtifactHistoryTable, ViewModel.ArtifactHistory);
        TableViewHelper.Attach(ArtifactCommitsTable, ViewModel.ArtifactCommits);

        ChangesTable.RowContextFlyoutOpening += ChangesTable_RowContextFlyoutOpening;
        ExtractionCommitsTable.RowContextFlyoutOpening += (_, e) => ShowCopyMenu(ExtractionCommitsTable, e, ViewModel.ExtractionCommits.HasSelection);
        ContentTable.RowContextFlyoutOpening += (_, e) => ShowCopyMenu(ContentTable, e, ViewModel.ContentMatches.HasSelection);
        ArtifactHistoryTable.RowContextFlyoutOpening += (_, e) => ShowCopyMenu(ArtifactHistoryTable, e, ViewModel.ArtifactHistory.HasSelection);
        ArtifactCommitsTable.RowContextFlyoutOpening += (_, e) => ShowCopyMenu(ArtifactCommitsTable, e, ViewModel.ArtifactCommits.HasSelection);

        ViewModel.ArtifactRequested += ViewModel_ArtifactRequested;
    }

    public SeniorAuditViewModel ViewModel { get; }

    public override ToolViewModelBase ToolViewModel => ViewModel;

    public Predicate<TableViewConditionalCellStyleContext> IsPendingChange { get; } =
        context => context.DataItem is ChangeItem { Origin: ChangeOrigin.Pending };

    public Predicate<TableViewConditionalCellStyleContext> IsSavedWithoutChangeChange { get; } =
        context => context.DataItem is ChangeItem { IsSavedWithoutChange: true };

    public Predicate<TableViewConditionalCellStyleContext> IsRemovedChange { get; } =
        context => context.DataItem is ChangeItem { IsRemoved: true };

    public Predicate<TableViewConditionalCellStyleContext> IsAddedChange { get; } =
        context => context.DataItem is ChangeItem { IsAdded: true };

    public Predicate<TableViewConditionalCellStyleContext> IsPendingCommit { get; } =
        context => context.DataItem is CommitItem { IsPending: true };

    public static FontWeight NodeWeight(bool isGroup) => isGroup ? FontWeights.SemiBold : FontWeights.Normal;

    public static Visibility VisibleWhenEmpty(IReadOnlyList<ReportCardItem> items) =>
        items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

    private void SectionSelector_SelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        ExtractionPanel.Visibility = Visible(sender.SelectedItem == ExtractionSection);
        ChangesPanel.Visibility = Visible(sender.SelectedItem == ChangesSection);
        ArtifactsPanel.Visibility = Visible(sender.SelectedItem == ArtifactsSection);
    }

    private void ArtifactSectionSelector_SelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        FilesPanel.Visibility = Visible(sender.SelectedItem == FilesSection);
        ArtifactHistoryTable.Visibility = Visible(sender.SelectedItem == HistorySection);
        CommitsPanel.Visibility = Visible(sender.SelectedItem == CommitsSection);
    }

    private static Visibility Visible(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    private void FolderBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            e.Handled = true;
            ViewModel.RefreshCommand.Execute(null);
        }
    }

    private void SearchBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            e.Handled = true;
            ViewModel.SearchCommand.Execute(null);
        }
    }

    // Usa o item que entrou na seleção: durante o evento o SelectedItem da TreeView pode ainda ser o anterior.
    private void ArtifactTree_SelectionChanged(TreeView sender, TreeViewSelectionChangedEventArgs args)
    {
        var added = args.AddedItems.FirstOrDefault();
        var node = added as ArtifactNode ?? (added as TreeViewNode)?.Content as ArtifactNode;
        if (node is not null)
        {
            ViewModel.SelectedNode = node;
        }
        else if (args.RemovedItems.Count > 0 && sender.SelectedItem is null)
        {
            ViewModel.SelectedNode = null;
        }
    }

    // Pedido do ViewModel (Ir para o artefato): mostra a aba e, depois que a árvore se atualiza (ancestrais
    // expandidos), seleciona o nó e rola a árvore até ele.
    private void ViewModel_ArtifactRequested(object? sender, ArtifactNode? node)
    {
        SectionSelector.SelectedItem = ArtifactsSection;
        if (node is not null)
        {
            DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => SelectAndReveal(node));
        }
    }

    // A árvore é virtualizada: um nó só existe na lista se todos os pais estiverem expandidos, e o IsExpanded
    // do item só é aplicado quando o contêiner do pai existe. Por isso o caminho é percorrido do schema até o
    // artefato: cada pai é rolado para a área visível e expandido pelo próprio TreeViewItem.
    private void SelectAndReveal(ArtifactNode node)
    {
        ArtifactTree.UpdateLayout();
        var path = new List<ArtifactNode>();
        for (var current = node; current is not null; current = current.Parent)
        {
            path.Insert(0, current);
        }

        TreeViewItem? container = null;
        foreach (var item in path)
        {
            container = RealizeContainer(item);
            if (container is null)
            {
                break;
            }

            if (item != node && !container.IsExpanded)
            {
                container.IsExpanded = true;
                ArtifactTree.UpdateLayout();
            }
        }

        // O TreeView.SelectedItem definido por código às vezes é ignorado até o primeiro clique na árvore;
        // o SelectedNode do nó do contêiner é aplicado sempre.
        container ??= RealizeContainer(node);
        if (container is not null && ArtifactTree.NodeFromContainer(container) is { } treeNode)
        {
            ArtifactTree.SelectedNode = treeNode;
        }
        else
        {
            ArtifactTree.SelectedItem = node;
        }

        // Os itens acabados de expandir só têm a posição final depois de medidos: rola no passo seguinte.
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            ArtifactTree.UpdateLayout();
            if (RealizeContainer(node) is { } target)
            {
                target.StartBringIntoView(new BringIntoViewOptions { VerticalAlignmentRatio = 0.4, AnimationDesired = false });
                target.Focus(FocusState.Programmatic);
            }
        });
    }

    // A lista interna da TreeView contém TreeViewNode (com o item em Content) ou o próprio item.
    private static object? FindListItem(ListViewBase list, ArtifactNode item) =>
        list.Items.FirstOrDefault(i => i == item || (i as TreeViewNode)?.Content == item);

    private TreeViewItem? RealizeContainer(ArtifactNode item)
    {
        if (ArtifactTree.ContainerFromItem(item) is TreeViewItem realized)
        {
            return realized;
        }

        if (FindDescendant<ListViewBase>(ArtifactTree) is not { } list || FindListItem(list, item) is not { } listItem)
        {
            return null;
        }

        list.ScrollIntoView(listItem, ScrollIntoViewAlignment.Leading);
        list.UpdateLayout();
        return ArtifactTree.ContainerFromItem(item) as TreeViewItem
               ?? list.ContainerFromItem(listItem) as TreeViewItem;
    }

    private static T? FindDescendant<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if ((child as T ?? FindDescendant<T>(child)) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    private void ReportLine_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is ReportLineItem { Artifact: { } artifact })
        {
            ViewModel.GoToArtifact(artifact);
        }
    }

    private void ChangesTable_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (ViewModel.Changes.SelectedItem is { Artifact: { } artifact })
        {
            ViewModel.GoToArtifact(artifact);
        }
    }

    private void ChangesTable_RowContextFlyoutOpening(object? sender, TableViewRowContextFlyoutEventArgs e)
    {
        if (e.Flyout is MenuFlyout menu)
        {
            FillChangesMenu(menu, e.Item);
        }
    }

    private void FillChangesMenu(MenuFlyout menu, object? item)
    {
        menu.Items.Clear();
        if (item is ChangeItem { Artifact: { } artifact })
        {
            menu.Add($"Ir para o artefato {artifact.FullName}", Glyphs.GoTo, () => ViewModel.GoToArtifact(artifact));
            menu.AddSeparator();
        }

        menu.AddCopyItems(ChangesTable, item, ViewModel.Changes.HasSelection);
    }

    private static void ShowCopyMenu(TableView table, TableViewRowContextFlyoutEventArgs e, bool hasSelection)
    {
        if (e.Flyout is MenuFlyout menu)
        {
            menu.Items.Clear();
            menu.AddCopyItems(table, e.Item, hasSelection);
        }
    }
}
