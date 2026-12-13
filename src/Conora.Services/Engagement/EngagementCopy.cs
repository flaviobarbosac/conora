using System.Globalization;

namespace Conora.Services.Engagement;

public sealed record PushCopy(string Key, string Title, string Body, string? Context = null);

/// <summary>Conversation-style push texts. Daily reminder: title ≤30, body ≤90.</summary>
public static class EngagementCopy
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public static string FirstName(string? fullName)
    {
        var name = (fullName ?? string.Empty).Trim();
        if (name.Length == 0)
            return "oi";
        var space = name.IndexOf(' ');
        return space < 0 ? name : name[..space];
    }

    public static IReadOnlyList<PushCopy> DailyReminder =>
    [
        new("any_zerado", "Hoje foi zerado?", "{name}, hoje você não gastou nada mesmo? Nem um cafezinho, nem o mercado?"),
        new("any_fim", "Bateu o fim do dia", "O que saiu do bolso hoje? Lança agora que ainda está fresco na cabeça."),
        new("any_pix", "Pergunta rápida", "Teve pix, cartão ou dinheiro hoje? Leva 10 segundos pra lançar."),
        new("any_conora", "Conora aqui", "Passei pra saber do seu dia. Alguma comprinha que eu deva saber?"),
        new("any_toque", "Seu dia em 1 toque", "Gastou algo hoje? Se não, toca em \"Não gastei nada\" e pronto."),
        new("friday", "Sextou?", "Sexta chegou! Já lança o happy hour antes que ele vire mistério na fatura.", "friday"),
        new("weekend", "Fim de semana", "Fim de semana costuma ter gasto escondido: delivery, passeio, padaria. Lembra de algum?", "weekend"),
        new("streak", "Não deixa cair", "Sua sequência está em {streak} dias. Um lançamento (ou um \"não gastei\") e ela continua.", "streak"),
        new("category_day", "Dia de {category}?", "Você costuma ir ao {category} nas {weekday}. Hoje teve compra?", "frequent_category"),
        new("payday", "Caiu o salário", "Dia de pagamento! Bom momento pra separar as contas fixas do mês.", "payday")
    ];

    public static PushCopy Pick(
        IReadOnlyList<PushCopy> bank,
        IReadOnlySet<string> usedKeys,
        string? preferredContext = null)
    {
        IEnumerable<PushCopy> pool = bank.Where(c => !usedKeys.Contains(c.Key));
        if (preferredContext is not null)
        {
            var contextual = pool.Where(c => c.Context == preferredContext).ToList();
            if (contextual.Count > 0)
                pool = contextual;
            else
                pool = bank.Where(c => c.Context is null && !usedKeys.Contains(c.Key));
        }
        else
        {
            pool = pool.Where(c => c.Context is null);
        }

        var list = pool.ToList();
        if (list.Count == 0)
            list = bank.Where(c => c.Context is null || c.Context == preferredContext).ToList();
        if (list.Count == 0)
            list = bank.ToList();
        return list[Random.Shared.Next(list.Count)];
    }

    public static string Format(string template, string name, int streak = 0, string category = "mercado", string weekday = "quintas")
        => template
            .Replace("{name}", name, StringComparison.Ordinal)
            .Replace("{streak}", streak.ToString(PtBr), StringComparison.Ordinal)
            .Replace("{category}", category, StringComparison.Ordinal)
            .Replace("{weekday}", weekday, StringComparison.Ordinal);

    public static PushCopy Journey(string step, string name) => step switch
    {
        "D0" => new("journey_d0", "Primeiro lançamento",
            $"{name}, qual foi o último gasto que você lembra? Café, mercado, uber? Lança aqui em 10 segundos."),
        "D1" => new("journey_d1", "Dica 1: orçamento",
            "Dica 1: monte seu orçamento do mês em 3 minutos. Abre aqui e ajusta o que fizer sentido."),
        "D3" => new("journey_d3", "Dica: rendas",
            "Dica 3: já cadastrou quanto entra por mês? Sem isso eu não consigo te mostrar quanto sobra."),
        "D5" => new("journey_d5", "Dica: contas fixas",
            "Dica 4: aluguel, luz, internet... Cadastra as contas fixas uma vez e eu lembro todo mês."),
        "D8" => new("journey_d8", "Dica: hábito",
            "Dica: o melhor horário pra lançar é agora, com o dia fresco na cabeça. O que saiu do bolso hoje?"),
        "D10" => new("journey_d10", "Dica: me conta",
            "Dica 2: você já usava planilha ou outro app pra controlar gastos? Me conta que eu ajusto."),
        "D14" => new("journey_d14", "Primeira semana",
            "Sua primeira semana com o Conora. Quer ver o resumo no Raio-X da Vida Financeira?"),
        "D16" => new("journey_d16", "Dica: família",
            "Dica 5: o Conora fica melhor a dois. Chama quem divide as contas com você."),
        "D18" => new("journey_d18", "Dica: lembrete",
            "Dica 6: qual o melhor horário pra eu te lembrar de lançar? Escolhe aqui."),
        "D30" => new("journey_d30", "Raio-X da Vida Financeira",
            "Um mês juntos! Já dá pra fechar e ver seu Raio-X da Vida Financeira. Bora?"),
        _ => new("journey_generic", "Conora", $"{name}, tenho uma dica rápida pra você.")
    };

    public static PushCopy Reengagement(int daysAway, string name) => daysAway switch
    {
        <= 3 => new("re_3", "Sumiu?", $"Sumiu, {name}! Tudo certo? Lança só o maior gasto da semana e a gente retoma daí."),
        <= 7 => new("re_7", "Uma semana", "Faz uma semana que eu não sei dos seus gastos. Quer recomeçar do zero, sem precisar lançar o que passou?"),
        <= 14 => new("re_14", "Volta com o essencial", "Que tal voltar só com o essencial? Lança o gasto de hoje e eu cuido do resto da conta."),
        _ => new("re_30", "Fico por aqui", "Fico por aqui sem incomodar. Quando quiser retomar, seu Raio-X da Vida Financeira está te esperando.")
    };

    public static PushCopy TrialConversion(
        string milestone,
        string name,
        string priceIndividual,
        string priceDuo,
        bool mentionDuo = false)
    {
        var duoHint = mentionDuo
            ? $" Ou o Duo, a R$ {priceDuo}/mês, pra dividir o controle."
            : string.Empty;

        return milestone switch
        {
            "half" => new("trial_half", "Metade do teste",
                $"Metade do seu teste já foi, {name}. Bora pro Raio-X da Vida Financeira?{duoHint}"),
            "d23" => new("trial_d23", "Faltam 7 dias",
                $"Faltam 7 dias de teste. Assina a partir de R$ {priceIndividual}/mês.{duoHint}"),
            "d27" => new("trial_d27", "Faltam 3 dias",
                $"Faltam 3 dias de teste. Assina a partir de R$ {priceIndividual}/mês.{duoHint}"),
            "d30" => new("trial_d30", "Último dia",
                $"Hoje é o último dia do teste. Assina agora e não perde o que você construiu.{duoHint}"),
            "after1" => new("trial_after1", "Teste acabou",
                "Seu teste acabou, mas seus dados estão guardados. Quando quiser voltar, é só assinar."),
            "after7" => new("trial_after7", "Ainda está aqui",
                "Seus lançamentos continuam aqui. No plano anual, você paga 10 meses e leva 12."),
            "duo" => new("trial_duo", "Plano Duo",
                $"Pra dividir o controle com outra pessoa, o plano Duo sai por R$ {priceDuo} por mês."),
            _ => new("trial_generic", "Seu teste", $"{name}, seu teste no Conora continua. Quer ver o plano?")
        };
    }

    public static string JourneyRoute(string step) => step switch
    {
        "D0" or "D8" => "/lancamentos/novo",
        "D1" or "D5" => "/orcamento",
        "D3" => "/diagnostico",
        "D10" => "/jornada/como-controlava",
        "D14" or "D30" => "/raio-x",
        "D16" => "/membros",
        "D18" => "/configuracoes",
        _ => "/"
    };
}
