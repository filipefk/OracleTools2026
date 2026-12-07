namespace OracleTools2026.Presentation;

// Conteúdo mostrado no visualizador de código (somente leitura). Com OriginalText, mostra a diferença lado a lado
// (OriginalText à esquerda, Text à direita). Line e Highlight levam a uma linha e destacam um texto.
public sealed record CodeDocument(string FileName, string Text, string? OriginalText = null, int? Line = null, string? Highlight = null)
{
    public bool IsDiff => OriginalText is not null;
}
