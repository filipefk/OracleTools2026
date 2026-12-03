namespace OracleTools2026.Services;

// Falha do git.exe (não instalado, pasta fora de um repositório...), com a mensagem do próprio git.
public sealed class GitException(string message) : Exception(message);
