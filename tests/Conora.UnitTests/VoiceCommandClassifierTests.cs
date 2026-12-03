using Conora.Domain.Services;
using Xunit;

namespace Conora.UnitTests;

public class VoiceCommandClassifierTests
{
    [Fact]
    public void OpenBudget_navigates()
    {
        var result = VoiceCommandClassifier.Classify("abre a tela de orçamento");
        Assert.Equal(VoiceCommandClassifier.Navigate, result.Intent);
        Assert.Equal("/orcamento", result.Route);
    }

    [Fact]
    public void OpenRaioX_navigates()
    {
        var result = VoiceCommandClassifier.Classify("abre o raio-x");
        Assert.Equal("/raio-x", result.Route);
    }

    [Fact]
    public void PostExpense_isAnActionAndDoesNotSave()
    {
        var result = VoiceCommandClassifier.Classify("tô lançando aqui uma conta de água no valor de 200 reais");
        Assert.Equal(VoiceCommandClassifier.Action, result.Intent);
        Assert.Equal(VoiceCommandClassifier.CreateEntry, result.Action);
        Assert.Equal(200m, result.Entry?.Amount);
        Assert.Contains("água", result.Entry?.Description, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("Expense", result.Entry?.Type);
    }

    [Fact]
    public void FullSentence_fillsEveryField()
    {
        var result = VoiceCommandClassifier.Classify(
            "vamos lançar uma despesa de quinhentos reais, referente a INSS, ela é a pagar, foi realizada hoje, foi paga pela conta do Banco do Brasil, uma conta pessoal");
        Assert.Equal(VoiceCommandClassifier.Action, result.Intent);
        Assert.Equal("Expense", result.Entry?.Type);
        Assert.Equal(500m, result.Entry?.Amount);
        Assert.Equal("hoje", result.Entry?.Date);
        Assert.Contains("INSS", result.Entry?.Description);
        Assert.Contains("Banco do Brasil", result.Entry?.AccountName);
        Assert.Equal("Pessoal", result.Entry?.CategoryName);
    }

    [Fact]
    public void AmountOnly_startsEntryWithoutInventingTheRest()
    {
        var result = VoiceCommandClassifier.Classify("quero fazer um lançamento de 500 reais");
        Assert.Equal(VoiceCommandClassifier.Action, result.Intent);
        Assert.Equal(500m, result.Entry?.Amount);
        Assert.Equal("", result.Entry?.Type);
        Assert.Null(result.Entry?.Date);
        Assert.Null(result.Entry?.AccountName);
    }

    [Theory]
    [InlineData("mover pra tela de orçamento", "/orcamento")]
    [InlineData("ir pra tela de lançamentos", "/lancamentos")]
    [InlineData("ir pra orçamento", "/orcamento")]
    [InlineData("vai pra tela do raio-x", "/raio-x")]
    public void MoveToScreen_navigates(string transcript, string route)
    {
        var result = VoiceCommandClassifier.Classify(transcript);
        Assert.Equal(VoiceCommandClassifier.Navigate, result.Intent);
        Assert.Equal(route, result.Route);
    }

    [Fact]
    public void BudgetRegister_isABudget_notAScreen()
    {
        var result = VoiceCommandClassifier.Classify("registra o orçamento da categoria mercado no valor de 200 reais");
        Assert.Equal(VoiceCommandClassifier.CreateBudget, result.Action);
        Assert.Equal(200m, result.Entry?.Amount);
        Assert.Contains("mercado", result.Entry?.CategoryName);
    }

    [Fact]
    public void BudgetQuestion_isAReport_notAScreen()
    {
        var result = VoiceCommandClassifier.Classify("como está o orçamento?");
        Assert.Equal(VoiceCommandClassifier.Ask, result.Intent);
        Assert.Null(result.Route);
    }

    [Fact]
    public void MonthQuestion_isAReport()
    {
        var result = VoiceCommandClassifier.Classify("como está meu mês?");
        Assert.Equal(VoiceCommandClassifier.Ask, result.Intent);
        Assert.Null(result.Action);
    }

    [Fact]
    public void SpokenPayment_isIncome()
    {
        var result = VoiceCommandClassifier.Classify("lança um aporte de 200 reais no projeto viagem");
        Assert.Equal(VoiceCommandClassifier.Action, result.Intent);
        Assert.Equal(VoiceCommandClassifier.CreateEntry, result.Action);
        Assert.Equal("Income", result.Entry?.Type);
        Assert.Equal(200m, result.Entry?.Amount);
    }

    [Fact]
    public void Greeting_isNotACommand()
    {
        var result = VoiceCommandClassifier.Classify("bom dia");
        Assert.Equal(VoiceCommandClassifier.Ask, result.Intent);
        Assert.True(VoiceCommandClassifier.LooksLikeGreeting("bom dia"));
        Assert.True(VoiceCommandClassifier.LooksLikeOpen("como estamos hoje?"));
        Assert.Equal("Bom dia! Em que posso ajudar?", VoiceCommandClassifier.OpenFallback(new DateTime(2026, 10, 19, 9, 0, 0)));
        Assert.Equal("Boa tarde! Em que posso ajudar?", VoiceCommandClassifier.OpenFallback(new DateTime(2026, 10, 19, 15, 0, 0)));
        Assert.Equal("Boa noite! Em que posso ajudar?", VoiceCommandClassifier.OpenFallback(new DateTime(2026, 10, 19, 20, 0, 0)));
        Assert.Equal("", result.Reply);
        Assert.Null(result.Action);
    }

    [Fact]
    public void HelpQuestion_listsWhatIanCanDo()
    {
        var result = VoiceCommandClassifier.Classify("em que você pode me ajudar?");
        Assert.Equal(VoiceCommandClassifier.Ask, result.Intent);
        Assert.Equal(VoiceCommandClassifier.HelpReply, result.Reply);
        Assert.Equal("Posso abrir telas, lançar, ver seus números e explicar como fazer no Conora.", result.Reply);
        Assert.Null(result.Route);
        Assert.Null(result.Action);
    }

    [Theory]
    [InlineData("feche o sistema")]
    [InlineData("fecha o sistema")]
    [InlineData("feche o Conora")]
    [InlineData("fecha o conora")]
    [InlineData("fechar o Conora")]
    [InlineData("sair do Conora")]
    public void ExitPhrases_exitTheApp_notCloseMonth(string transcript)
    {
        var result = VoiceCommandClassifier.Classify(transcript);
        Assert.Equal(VoiceCommandClassifier.Action, result.Intent);
        Assert.Equal(VoiceCommandClassifier.ExitApp, result.Action);
        Assert.Equal("Encerrando.", result.Reply);
        Assert.True(VoiceCommandClassifier.IsExit(transcript));
    }

    [Theory]
    [InlineData("feche o mês")]
    [InlineData("fechar o mes")]
    [InlineData("fecha o mês")]
    public void CloseMonthPhrases_closeTheMonth(string transcript)
    {
        var result = VoiceCommandClassifier.Classify(transcript);
        Assert.Equal(VoiceCommandClassifier.CloseMonth, result.Action);
        Assert.False(VoiceCommandClassifier.IsExit(transcript));
        Assert.Null(result.CompetenceYm);
    }

    [Fact]
    public void CloseMonth_readsCompetenceFromSpeech()
    {
        var result = VoiceCommandClassifier.Classify("fecha o mês 2026-09");
        Assert.Equal(VoiceCommandClassifier.CloseMonth, result.Action);
        Assert.Equal("2026-09", result.CompetenceYm);
        Assert.Equal("2026-04", VoiceCommandClassifier.ReadCompetence("fecha o mês passado", new DateTime(2026, 5, 20)));
        Assert.Equal("2026-10", VoiceCommandClassifier.ReadCompetence("feche o mês de outubro", new DateTime(2026, 12, 2)));
        Assert.Null(VoiceCommandClassifier.ReadCompetence("feche o mês", new DateTime(2026, 12, 2)));
    }

    [Theory]
    [InlineData("repete o último")]
    [InlineData("repete o lançamento")]
    [InlineData("lança de novo")]
    [InlineData("de novo o mesmo")]
    public void RepeatPhrases_repeatTheLastEntry(string transcript)
        => Assert.Equal(VoiceCommandClassifier.RepeatEntry, VoiceCommandClassifier.Classify(transcript).Action);

    [Theory]
    [InlineData("desfaz o último")]
    [InlineData("desfaz o lançamento")]
    [InlineData("apaga o último")]
    public void UndoPhrases_undoTheLastEntry(string transcript)
        => Assert.Equal(VoiceCommandClassifier.UndoEntry, VoiceCommandClassifier.Classify(transcript).Action);

    [Fact]
    public void Invite_readsEmail_orLeavesItNull()
    {
        var withEmail = VoiceCommandClassifier.Classify("convida maria@exemplo.com para o grupo");
        Assert.Equal(VoiceCommandClassifier.InviteFamily, withEmail.Action);
        Assert.Equal("maria@exemplo.com", withEmail.Email);

        var spoken = VoiceCommandClassifier.Classify("convidar maria arroba exemplo ponto com");
        Assert.Equal("maria@exemplo.com", spoken.Email);

        var without = VoiceCommandClassifier.Classify("quero convidar alguém");
        Assert.Equal(VoiceCommandClassifier.InviteFamily, without.Action);
        Assert.Null(without.Email);
    }

    [Theory]
    [InlineData("como convido alguém?")]
    [InlineData("como fecho o mês?")]
    [InlineData("como faço um lançamento?")]
    [InlineData("como lanço uma despesa?")]
    public void HowTo_isAnAsk_notACommand(string transcript)
    {
        var result = VoiceCommandClassifier.Classify(transcript);
        Assert.Equal(VoiceCommandClassifier.Ask, result.Intent);
        Assert.Null(result.Action);
        Assert.True(VoiceCommandClassifier.LooksLikeHowTo(transcript));
    }

    [Theory]
    [InlineData("como marco dívida no fechamento")]
    [InlineData("como marcar a dívida")]
    [InlineData("como marcar dívida")]
    [InlineData("onde marco a dívida")]
    [InlineData("o que é dívida?")]
    [InlineData("como eu abro o orçamento?")]
    [InlineData("como quito uma dívida?")]
    public void DebtHowTo_isAnAsk_notACommand(string transcript)
    {
        var result = VoiceCommandClassifier.Classify(transcript);
        Assert.Equal(VoiceCommandClassifier.Ask, result.Intent);
        Assert.Null(result.Action);
        Assert.True(VoiceCommandClassifier.LooksLikeHowTo(transcript));
    }

    [Theory]
    [InlineData("como está meu mês")]
    [InlineData("como estamos")]
    [InlineData("como vai")]
    [InlineData("como você pode me ajudar")]
    [InlineData("como vamos hoje")]
    public void StatusQuestions_areNotHowTo(string transcript)
        => Assert.False(VoiceCommandClassifier.LooksLikeHowTo(transcript));

    [Theory]
    [InlineData("convida joao@exemplo.com")]
    [InlineData("quero convidar a Maria arroba exemplo ponto com")]
    public void InvitePhrases_areInviteActions(string transcript)
    {
        var result = VoiceCommandClassifier.Classify(transcript);
        Assert.Equal(VoiceCommandClassifier.InviteFamily, result.Action);
        Assert.False(VoiceCommandClassifier.LooksLikeHowTo(transcript));
    }

    [Fact]
    public void ClockQuestion_staysAnAsk()
    {
        var result = VoiceCommandClassifier.Classify("que horas são agora?");
        Assert.Equal(VoiceCommandClassifier.Ask, result.Intent);
        Assert.Null(result.Route);
        Assert.Null(result.Action);
    }
}
