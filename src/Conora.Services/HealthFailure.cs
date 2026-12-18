namespace Conora.Services;

/// <summary>
/// Same titles the Saúde console stores for a request failure.
/// Expected failures are part of normal use. NeedsCorrection is a system failure.
/// </summary>
public static class HealthFailure
{
    public const string InvalidRequest = "Requisição inválida";
    public const string BusinessError = "Erro de negócio";
    public const string Unauthorized = "Não autorizado";
    public const string InvalidToken = "Token inválido";
    public const string Forbidden = "Acesso negado";
    public const string Internal = "Erro interno";

    /// <summary>
    /// 400 Requisição inválida, 400 Erro de negócio, 401 Não autorizado, 401 Token inválido.
    /// Access (403) stays with them: it does not ask for a correction.
    /// </summary>
    public static bool IsExpected(int statusCode, string? title)
    {
        var name = title?.Trim() ?? "";
        return statusCode switch
        {
            400 when name is InvalidRequest or BusinessError => true,
            401 when name is Unauthorized or InvalidToken => true,
            403 when name is Forbidden => true,
            _ => false
        };
    }

    /// <summary>
    /// Unhandled failure only. The handler stores it as 500 Erro interno.
    /// Mapped results (validation, business rule, password, token, access, 404, 409, 402, provider off)
    /// are expected or have no engineering change, so they stay quiet.
    /// </summary>
    public static bool NeedsEngineeringCorrection(int statusCode, string? title)
    {
        if (IsExpected(statusCode, title))
            return false;
        return statusCode >= 500 && string.Equals(title?.Trim(), Internal, StringComparison.Ordinal);
    }
}
