using OracleTools2026.Services;

namespace OracleTools2026.ViewModels.SeniorAudit;

// Carga de um painel de detalhe (diff, conteúdo do arquivo) disparada pela seleção: cada nova carga
// cancela a anterior, sem bloquear a tela como o RunAsync. Os erros são tratados aqui, porque a carga
// roda a partir de eventos de seleção.
public sealed class LatestOperation
{
    private CancellationTokenSource? _current;

    public async Task RunAsync(Func<CancellationToken, Task> operation, Action<string> showError)
    {
        _current?.Cancel();
        using var cancellation = new CancellationTokenSource();
        _current = cancellation;
        try
        {
            await operation(cancellation.Token);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write("Erro ao carregar detalhe (auditoria Senior)", ex);
            if (!cancellation.IsCancellationRequested)
            {
                showError(ex.Message);
            }
        }
        finally
        {
            if (ReferenceEquals(_current, cancellation))
            {
                _current = null;
            }
        }
    }

    public void Cancel() => _current?.Cancel();
}
