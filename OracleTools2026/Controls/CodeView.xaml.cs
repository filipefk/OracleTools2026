using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Web.WebView2.Core;
using OracleTools2026.Formatting;
using OracleTools2026.Presentation;
using OracleTools2026.Services;
using System.Text.Json;

namespace OracleTools2026.Controls;

// Visualizador de código somente leitura: Monaco (wwwroot/code-viewer.html) num WebView2, com realce de sintaxe,
// busca (Ctrl+F) e diferença lado a lado. Sem o WebView2 Runtime, mostra o texto num TextBox.
public sealed partial class CodeView : UserControl
{
    public static readonly DependencyProperty DocumentProperty = DependencyProperty.Register(
        nameof(Document), typeof(CodeDocument), typeof(CodeView),
        new PropertyMetadata(null, (d, _) => ((CodeView)d).OnDocumentChanged()));

    private const string HostName = "codigo.local";
    private const string PageUrl = "https://codigo.local/code-viewer.html";
    private const string ReadyMessage = "pronto";
    private const string ChangesMessagePrefix = "alteracoes:";

    private bool _started;
    private bool _ready;
    private bool _failed;

    public CodeView()
    {
        InitializeComponent();
        ActualThemeChanged += (_, _) => ApplyTheme();
        Loaded += (_, _) =>
        {
            ApplyBackground();
            if (Document is not null)
            {
                Start();
            }
        };
    }

    public CodeDocument? Document
    {
        get => (CodeDocument?)GetValue(DocumentProperty);
        set => SetValue(DocumentProperty, value);
    }

    private void OnDocumentChanged()
    {
        // A posição chega da página depois que o Monaco calcula a diferença.
        UpdateNavigator(0, -1);
        if (_failed)
        {
            ShowFallback();
        }
        else if (_ready)
        {
            _ = ShowDocumentAsync();
        }
        else if (Document is not null)
        {
            Start();
        }
    }

    // Só cria o WebView2 quando há algo para mostrar: as abas que não são abertas não pagam o custo.
    private async void Start()
    {
        if (_started)
        {
            return;
        }

        _started = true;
        try
        {
            if (!IsRuntimeAvailable())
            {
                Fail(null);
                return;
            }

            ApplyBackground();
            Viewer.Visibility = Visibility.Visible;
            SetLoading(true);

            // A pasta de dados (WEBVIEW2_USER_DATA_FOLDER) é definida no App, antes de existir qualquer WebView2.
            await Viewer.EnsureCoreWebView2Async();
            var core = Viewer.CoreWebView2;
            core.Settings.AreHostObjectsAllowed = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsZoomControlEnabled = false;
            core.Settings.IsGeneralAutofillEnabled = false;
            core.Settings.IsPasswordAutosaveEnabled = false;
            // Sem F5 (recarregaria a página), Ctrl+P etc.; o Monaco tem os próprios atalhos (Ctrl+F, Ctrl+C).
            core.Settings.AreBrowserAcceleratorKeysEnabled = false;
#if !DEBUG
            core.Settings.AreDevToolsEnabled = false;
#endif
            core.SetVirtualHostNameToFolderMapping(HostName, Path.Combine(AppContext.BaseDirectory, "wwwroot"),
                CoreWebView2HostResourceAccessKind.Allow);
            core.NavigationStarting += (_, e) =>
            {
                if (!e.Uri.StartsWith(PageUrl, StringComparison.OrdinalIgnoreCase))
                {
                    e.Cancel = true;
                }
            };
            core.NewWindowRequested += (_, e) => e.Handled = true;
            core.WebMessageReceived += Core_WebMessageReceived;
            core.Navigate(PageUrl);
        }
        catch (Exception ex)
        {
            Fail(ex);
        }
    }

    private static bool IsRuntimeAvailable()
    {
        try
        {
            return !string.IsNullOrEmpty(CoreWebView2Environment.GetAvailableBrowserVersionString());
        }
        catch (Exception)
        {
            return false;
        }
    }

    private void Fail(Exception? exception)
    {
        if (exception is not null)
        {
            DiagnosticLog.Write("Visualizador de código indisponível", exception);
        }

        _failed = true;
        SetLoading(false);
        Viewer.Visibility = Visibility.Collapsed;
        FallbackBox.Visibility = Visibility.Visible;
        ShowFallback();
    }

    private void ShowFallback()
    {
        FallbackBox.Text = Document switch
        {
            null => "",
            { IsDiff: true } d => $"--- Versão anterior ---\r\n{d.OriginalText}\r\n--- Versão atual ---\r\n{d.Text}",
            var d => d.Text
        };
    }

    private void Core_WebMessageReceived(CoreWebView2 sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (!e.Source.StartsWith(PageUrl, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        string? message;
        try
        {
            message = e.TryGetWebMessageAsString();
        }
        catch (ArgumentException)
        {
            return;
        }

        if (message is null)
        {
            return;
        }

        if (message.StartsWith(ChangesMessagePrefix, StringComparison.Ordinal))
        {
            ReadChangesPosition(message[ChangesMessagePrefix.Length..]);
        }
        else if (message == ReadyMessage)
        {
            _ready = true;
            ApplyTheme();
            _ = ShowDocumentAsync();
        }
    }

    private void ReadChangesPosition(string json)
    {
        // O diff foi calculado e exibido.
        SetLoading(false);
        try
        {
            using var position = JsonDocument.Parse(json);
            UpdateNavigator(position.RootElement.GetProperty("atual").GetInt32(), position.RootElement.GetProperty("total").GetInt32());
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            DiagnosticLog.Write("Visualizador de código: posição das alterações inválida", ex);
        }
    }

    // Setas de navegação: só na diferença lado a lado, com o Monaco carregado. Total negativo: ainda calculando.
    private void UpdateNavigator(int current, int total)
    {
        DiffNavigator.Visibility = _ready && !_failed && Document is { IsDiff: true } ? Visibility.Visible : Visibility.Collapsed;
        DiffPositionText.Text = total < 0 ? ""
            : total == 0 ? "Sem diferenças"
            : current == 0 ? $"{total} alteração(ões)"
            : $"Alteração {current} de {total}";
        PreviousChangeButton.IsEnabled = total > 0;
        NextChangeButton.IsEnabled = total > 0;
    }

    private void PreviousChangeButton_Click(object sender, RoutedEventArgs e) => _ = RunScriptAsync("irParaAlteracao", "anterior");

    private void NextChangeButton_Click(object sender, RoutedEventArgs e) => _ = RunScriptAsync("irParaAlteracao", "proxima");

    // No diff, o indicador de carregamento só some quando a página avisa a posição das alterações (diff calculado).
    private async Task ShowDocumentAsync()
    {
        var document = Document;
        var language = CodeLanguage.FromFileName(document?.FileName);
        if (document is { IsDiff: true })
        {
            await RunScriptAsync("mostrarDiff", new { original = document.OriginalText, modificado = document.Text, linguagem = language });
            return;
        }

        await RunScriptAsync("mostrarTexto", new
        {
            texto = document?.Text ?? "",
            linguagem = language,
            linha = document?.Line,
            termo = document?.Highlight is { Length: > 0 } highlight ? highlight : null
        });
        SetLoading(false);
    }

    private void SetLoading(bool loading)
    {
        LoadingPanel.Visibility = loading ? Visibility.Visible : Visibility.Collapsed;
        LoadingRing.IsActive = loading;
    }

    private void ApplyTheme()
    {
        ApplyBackground();
        if (_ready)
        {
            _ = RunScriptAsync("definirTema", ActualTheme == ElementTheme.Dark);
        }
    }

    // Mesmo fundo do Monaco, para não piscar branco no tema escuro enquanto a página carrega.
    private void ApplyBackground() =>
        Viewer.DefaultBackgroundColor = ActualTheme == ElementTheme.Dark
            ? ColorHelper.FromArgb(0xFF, 0x1E, 0x1E, 0x1E)
            : Colors.White;

    // A janela pode ter sido fechada no meio da chamada: o erro só vai para o log.
    private async Task RunScriptAsync(string function, object? argument)
    {
        try
        {
            await Viewer.ExecuteScriptAsync($"{function}({JsonSerializer.Serialize(argument)})");
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Visualizador de código: falha em {function}", ex);
        }
    }
}
