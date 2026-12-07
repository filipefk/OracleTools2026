namespace OracleTools2026.Formatting;

// Linguagem do realce de sintaxe do visualizador (identificadores do Monaco; "lsp" é definida na página).
public static class CodeLanguage
{
    public const string PlainText = "plaintext";

    public static string FromFileName(string? fileName) =>
        Path.GetExtension(fileName ?? "").ToLowerInvariant() switch
        {
            ".xml" or ".wsdl" or ".xsd" => "xml",
            ".lsp" => "lsp",
            ".yaml" or ".yml" => "yaml",
            ".sql" => "sql",
            _ => PlainText
        };
}
