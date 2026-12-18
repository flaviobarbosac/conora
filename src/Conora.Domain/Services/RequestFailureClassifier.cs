namespace Conora.Domain.Services;

/// <summary>
/// Separa falhas já gravadas em request_failures: o que pede correção e o que é
/// validação ou senha/token recusado. A regra usa só o código e o título curto.
/// </summary>
public static class RequestFailureClassifier
{
    public const string Correction = "fix";
    public const string Expected = "expected";

    public static string Classify(int statusCode, string? title)
        => IsExpected(statusCode, title) ? Expected : Correction;

    public static bool IsExpected(int statusCode, string? title)
    {
        var text = (title ?? "").Trim();
        if (statusCode == 400)
        {
            return text.Equals("Requisição inválida", StringComparison.OrdinalIgnoreCase)
                || text.Equals("Erro de negócio", StringComparison.OrdinalIgnoreCase);
        }

        if (statusCode != 401)
            return false;

        // Títulos gravados para senha recusada e token recusado.
        return text.Equals("Não autorizado", StringComparison.OrdinalIgnoreCase)
            || text.Equals("Token inválido", StringComparison.OrdinalIgnoreCase);
    }
}
