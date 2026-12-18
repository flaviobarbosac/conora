using Conora.Domain.Services;
using Xunit;

namespace Conora.UnitTests;

public class RequestFailureClassifierTests
{
    [Theory]
    [InlineData(400, "Requisição inválida")]
    [InlineData(400, " requisição inválida ")]
    [InlineData(400, "Erro de negócio")]
    [InlineData(400, "erro de negócio")]
    [InlineData(401, "Não autorizado")]
    [InlineData(401, "não autorizado")]
    [InlineData(401, "Token inválido")]
    [InlineData(401, " token inválido ")]
    public void Expected_validation_and_auth_refusal(int status, string title)
        => Assert.Equal(RequestFailureClassifier.Expected, RequestFailureClassifier.Classify(status, title));

    [Theory]
    [InlineData(400, "Outro")]
    [InlineData(401, "Outro")]
    [InlineData(401, "")]
    [InlineData(403, "Acesso negado")]
    [InlineData(404, "Recurso não encontrado")]
    [InlineData(409, "Mês fechado")]
    [InlineData(500, "Erro interno")]
    [InlineData(500, "Requisição inválida")]
    [InlineData(402, "Conta bloqueada")]
    public void Correction_for_everything_else(int status, string title)
        => Assert.Equal(RequestFailureClassifier.Correction, RequestFailureClassifier.Classify(status, title));

    [Fact]
    public void Null_title_needs_correction()
        => Assert.Equal(RequestFailureClassifier.Correction, RequestFailureClassifier.Classify(500, null));
}
