using Microsoft.UI.Dispatching;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using WinUI.TableView;
using VirtualKeyModifiers = Windows.System.VirtualKeyModifiers;

namespace OracleTools2026.Controls;

// Comportamento de mouse das listas, por cima do WinUI.TableView 1.5.1:
// - sem seleção por arraste (a biblioteca não tem opção para desligá-la);
// - clique esquerdo seleciona só o item, Ctrl alterna itens e Shift seleciona o intervalo;
// - clique direito seleciona só o item e abre o RowContextFlyout ancorado na tabela. A biblioteca o
//   ancora na linha, que é redesenhada quando a seleção muda, e às vezes o menu não abria.
public partial class ToolTableView : TableView
{
    private static readonly Windows.UI.ViewManagement.AccessibilitySettings Accessibility = new();

    private HashSet<object> _selectionBeforeInput = new(ReferenceEqualityComparer.Instance);
    private bool _snapshotPending;
    private int? _anchorIndex;
    private List<int>? _pendingSelection;
    private object? _rightPressedItem;
    private bool _ignoreNextContextRequest;
    private bool _raisingMenu;

    public ToolTableView()
    {
        AddHandler(PointerPressedEvent, new PointerEventHandler(Table_PointerPressed), handledEventsToo: true);
        AddHandler(PointerReleasedEvent, new PointerEventHandler(Table_PointerReleased), handledEventsToo: true);
        ContextRequested += Table_ContextRequested;
        SelectionChanged += (_, _) => ScheduleSelectionSnapshot();
        ContainerContentChanging += Table_ContainerContentChanging;
    }

    // Célula do último clique direito, usada pelo "Copiar célula" do menu de contexto.
    public TableViewColumn? ContextColumn { get; private set; }

    public object? ContextItem { get; private set; }

    // A base estende a seleção pelo retângulo de arraste (e rola a lista) enquanto o botão esquerdo
    // está pressionado; sem chamá-la, o clique seleciona só a linha sob o mouse.
    protected override void OnPointerMoved(PointerRoutedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        base.OnPointerMoved(e);
    }

    // A biblioteca abre o menu pelo ContextRequested da célula/linha; ele é aberto só por ShowRowMenu.
    protected override void OnRowContextFlyoutOpening(TableViewRowContextFlyoutEventArgs args)
    {
        if (!_raisingMenu)
        {
            args.Handled = true;
            return;
        }

        base.OnRowContextFlyoutOpening(args);
    }

    // Roda depois do tratamento da biblioteca (handledEventsToo) e define a seleção final.
    private void Table_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        var source = e.OriginalSource as DependencyObject;
        if (FindAncestor<TableViewRow>(source) is not { Content: { } item } row || IsInsideButton(source, row))
        {
            return;
        }

        var index = Items.IndexOf(item);
        if (index < 0)
        {
            return;
        }

        var properties = e.GetCurrentPoint(this).Properties;
        if (properties.IsLeftButtonPressed)
        {
            _ignoreNextContextRequest = false;
            _pendingSelection = SelectionForClick(index, e.KeyModifiers);
            ApplySelection(_pendingSelection);
        }
        else if (properties.IsRightButtonPressed)
        {
            _ignoreNextContextRequest = true;
            _rightPressedItem = item;
            ContextItem = item;
            ContextColumn = FindAncestor<TableViewCell>(source)?.Column;
            _anchorIndex = index;
            ApplySelection([index]);
        }
    }

    private void Table_PointerReleased(object sender, PointerRoutedEventArgs e)
    {
        var point = e.GetCurrentPoint(this);
        switch (point.Properties.PointerUpdateKind)
        {
            // O ListView nativo pode mudar a seleção no próprio clique (ex.: com Shift); reaplica a do clique.
            case PointerUpdateKind.LeftButtonReleased when _pendingSelection is { } selection:
                _pendingSelection = null;
                DispatcherQueue.TryEnqueue(() => ApplySelection(selection));
                break;

            // Adiado para depois de a tabela reaplicar os estilos das linhas cuja seleção mudou.
            case PointerUpdateKind.RightButtonReleased when _rightPressedItem is { } item:
                _rightPressedItem = null;
                var position = point.Position;
                DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => ShowRowMenu(item, position));
                break;
        }
    }

    // Clique direito do mouse já tratado em Table_PointerReleased; aqui ficam o teclado (Shift+F10,
    // tecla Menu), sem posição, e o toque/caneta (pressionar e segurar).
    private void Table_ContextRequested(UIElement sender, ContextRequestedEventArgs e)
    {
        e.Handled = true;
        if (e.TryGetPosition(this, out var position))
        {
            if (_ignoreNextContextRequest)
            {
                _ignoreNextContextRequest = false;
                return;
            }

            if (FindAncestor<TableViewRow>(e.OriginalSource as DependencyObject) is { Content: { } touched })
            {
                SelectForMenu(touched, FindAncestor<TableViewCell>(e.OriginalSource as DependencyObject)?.Column);
                DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => ShowRowMenu(touched, position));
            }

            return;
        }

        var item = FindAncestor<TableViewRow>(e.OriginalSource as DependencyObject)?.Content ?? SelectedItem;
        if (item is not null)
        {
            SelectForMenu(item, null);
            DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => ShowRowMenu(item, null));
        }
    }

    private void SelectForMenu(object item, TableViewColumn? column)
    {
        ContextItem = column is null ? null : item;
        ContextColumn = column;

        var index = Items.IndexOf(item);
        if (index >= 0)
        {
            _anchorIndex = index;
            ApplySelection([index]);
        }
    }

    // Sem posição (teclado), o menu é ancorado na linha.
    private void ShowRowMenu(object item, Point? position)
    {
        var index = Items.IndexOf(item);
        if (RowContextFlyout is not { } flyout || index < 0 || ContainerFromIndex(index) is not TableViewRow row)
        {
            return;
        }

        var args = new TableViewRowContextFlyoutEventArgs(index, row, item, flyout);
        _raisingMenu = true;
        try
        {
            OnRowContextFlyoutOpening(args);
        }
        finally
        {
            _raisingMenu = false;
        }

        if (args.Handled || flyout is MenuFlyout { Items.Count: 0 })
        {
            return;
        }

        var options = new FlyoutShowOptions { ShowMode = FlyoutShowMode.Standard };
        if (position is { } point)
        {
            options.Position = point;
            flyout.ShowAt(this, options);
        }
        else
        {
            flyout.ShowAt(row, options);
        }
    }

    private List<int> SelectionForClick(int index, VirtualKeyModifiers modifiers)
    {
        var ctrl = modifiers.HasFlag(VirtualKeyModifiers.Control);
        var shift = modifiers.HasFlag(VirtualKeyModifiers.Shift);
        if (SelectionMode is not (ListViewSelectionMode.Extended or ListViewSelectionMode.Multiple))
        {
            _anchorIndex = index;
            return [index];
        }

        if (shift && _anchorIndex is { } anchor && anchor < Items.Count)
        {
            var range = Enumerable.Range(Math.Min(anchor, index), Math.Abs(anchor - index) + 1);
            return ctrl ? [.. IndexesBeforeInput().Union(range).Order()] : [.. range];
        }

        _anchorIndex = index;
        if (!ctrl)
        {
            return [index];
        }

        var selected = IndexesBeforeInput();
        if (!selected.Remove(index))
        {
            selected.Add(index);
        }

        return [.. selected.Order()];
    }

    // Seleção antes do clique: a biblioteca já mudou a seleção quando este código roda, mas o
    // instantâneo só é atualizado depois do processamento do clique (ScheduleSelectionSnapshot).
    private HashSet<int> IndexesBeforeInput()
    {
        var indexes = new HashSet<int>();
        for (var i = 0; i < Items.Count; i++)
        {
            if (Items[i] is { } item && _selectionBeforeInput.Contains(item))
            {
                indexes.Add(i);
            }
        }

        return indexes;
    }

    private void ScheduleSelectionSnapshot()
    {
        if (_snapshotPending)
        {
            return;
        }

        _snapshotPending = true;
        DispatcherQueue.TryEnqueue(() =>
        {
            _snapshotPending = false;
            _selectionBeforeInput = new HashSet<object>(SelectedItems, ReferenceEqualityComparer.Instance);
        });
    }

    // Só altera a seleção se ela for diferente, para não disparar SelectionChanged à toa.
    private void ApplySelection(List<int> indexes)
    {
        var valid = indexes.Where(i => i >= 0 && i < Items.Count).ToList();
        var current = SelectedRanges.SelectMany(r => Enumerable.Range(r.FirstIndex, (int)r.Length)).ToHashSet();
        if (current.SetEquals(valid))
        {
            return;
        }

        if (SelectionMode is ListViewSelectionMode.Single)
        {
            SelectedIndex = valid.Count > 0 ? valid[0] : -1;
            return;
        }

        SelectedItems.Clear();
        var start = 0;
        for (var i = 1; i <= valid.Count; i++)
        {
            if (i == valid.Count || valid[i] != valid[i - 1] + 1)
            {
                SelectRange(new ItemIndexRange(valid[start], (uint)(i - start)));
                start = i;
            }
        }
    }

    // O template da linha resolve as cores de seleção (TableViewRowBackgroundSelected...) no próprio
    // dicionário da biblioteca, então substituir as chaves no App.xaml não tem efeito. As cores de
    // seleção do AppStyles (SelectionAccent*) são aplicadas direto no ListViewItemPresenter da linha.
    private void Table_ContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        if (args.ItemContainer is not TableViewRow row)
        {
            return;
        }

        row.Loaded -= Row_Loaded;
        row.Loaded += Row_Loaded;
        row.ActualThemeChanged -= Row_ActualThemeChanged;
        row.ActualThemeChanged += Row_ActualThemeChanged;
        ApplySelectionBrushes(row);
    }

    private static void Row_Loaded(object sender, RoutedEventArgs e) => ApplySelectionBrushes((TableViewRow)sender);

    private static void Row_ActualThemeChanged(FrameworkElement sender, object args) => ApplySelectionBrushes((TableViewRow)sender);

    private static void ApplySelectionBrushes(TableViewRow row)
    {
        if (VisualTreeHelper.GetChildrenCount(row) == 0 || VisualTreeHelper.GetChild(row, 0) is not ListViewItemPresenter presenter
            || Accessibility.HighContrast)
        {
            return;
        }

        var theme = row.ActualTheme == ElementTheme.Light ? "Light" : "Dark";
        if (ThemeBrush(theme, "SelectionAccentBrush") is { } selected)
        {
            presenter.SelectedBackground = selected;
        }

        if (ThemeBrush(theme, "SelectionAccentPointerOverBrush") is { } pointerOver)
        {
            presenter.SelectedPointerOverBackground = pointerOver;
        }

        if (ThemeBrush(theme, "SelectionAccentPressedBrush") is { } pressed)
        {
            presenter.SelectedPressedBackground = pressed;
        }

        if (ThemeBrush(theme, "SelectionAccentDisabledBrush") is { } disabled)
        {
            presenter.SelectedDisabledBackground = disabled;
        }
    }

    private static Brush? ThemeBrush(string theme, string key)
    {
        foreach (var dictionary in Application.Current.Resources.MergedDictionaries)
        {
            if (dictionary.ThemeDictionaries.TryGetValue(theme, out var themed) && themed is ResourceDictionary resources
                && resources.TryGetValue(key, out var value) && value is Brush brush)
            {
                return brush;
            }
        }

        return null;
    }

    private static bool IsInsideButton(DependencyObject? element, DependencyObject row)
    {
        for (; element is not null && element != row; element = VisualTreeHelper.GetParent(element))
        {
            if (element is ButtonBase or TextBox)
            {
                return true;
            }
        }

        return false;
    }

    private static T? FindAncestor<T>(DependencyObject? element) where T : DependencyObject
    {
        while (element is not null and not T)
        {
            element = VisualTreeHelper.GetParent(element);
        }

        return element as T;
    }
}
