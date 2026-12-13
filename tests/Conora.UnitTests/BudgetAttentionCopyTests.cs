using Conora.Services;
using Xunit;

namespace Conora.UnitTests;

public class BudgetAttentionCopyTests
{
    [Fact]
    public void Message_is_conversational_without_percent()
    {
        Assert.Equal(
            "Aluguel já chegou no alerta que você definiu. Quer olhar?",
            BudgetAttentionCopy.Message("Aluguel"));
    }

    [Fact]
    public void Route_opens_attention_list()
    {
        Assert.Equal("/atencao?competenceYm=2026-12", BudgetAttentionCopy.Route("2026-12"));
    }
}
