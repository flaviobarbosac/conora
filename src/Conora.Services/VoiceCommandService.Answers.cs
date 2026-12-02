using System.Globalization;
using Conora.Domain.Services;
using Conora.Services.Contracts;

namespace Conora.Services;

/// <summary>Spoken answers the server builds itself: help from the help center and numbers from the logged-in account.</summary>
public sealed partial class VoiceCommandService
{
    private const int MaxSpokenHelpLength = 280;

    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    private static readonly string[] MonthLabels =
        ["janeiro", "fevereiro", "março", "abril", "maio", "junho", "julho", "agosto", "setembro", "outubro", "novembro", "dezembro"];

    private static readonly HashSet<string> HelpStopWords = new(StringComparer.Ordinal)
    {
        "como", "faco", "fazer", "posso", "para", "pra", "pro", "quero", "voce", "meu", "minha", "uma", "com", "por",
        "que", "dos", "das", "nos", "nas", "esse", "essa", "isso", "aqui", "tela", "app", "conora", "funciona",
        "algum", "alguem", "alguma", "mais", "tambem", "pode", "ajuda", "ajudar", "eu", "se", "faz",
    };

    private static readonly Dictionary<string, string> ModuleRoutes = new(StringComparer.Ordinal)
    {
        ["membros"] = "/membros",
        ["inicio"] = "/",
        ["lancamentos"] = "/lancamentos",
        ["raio-x"] = "/raio-x",
        ["orcamento"] = "/orcamento",
        ["contas"] = "/contas",
        ["cartoes"] = "/cartoes",
        ["categorias"] = "/categorias",
        ["projetos"] = "/projetos",
        ["patrimonio"] = "/patrimonio",
        ["diagnostico"] = "/diagnostico",
        ["relatorios"] = "/relatorios",
        ["importar"] = "/importar",
        ["mes"] = "/mes",
        ["plano"] = "/plano",
        ["whatsapp"] = "/whatsapp",
        ["configuracoes"] = "/configuracoes",
    };

    private enum AccountTopic
    {
        None,
        Patrimony,
        Projects,
        MonthClosed,
        Budget,
        Balance,
        Result,
        Expense,
        Income,
    }

    // ---- Help ----

    /// <summary>
    /// Capability questions get the short HelpReply. How-to questions pick the best help-center field
    /// and speak it. Null when the transcript is not a help question.
    /// </summary>
    private (string Reply, string? Route)? ResolveHelp(string transcript)
    {
        var howTo = VoiceCommandClassifier.LooksLikeHowTo(transcript);
        if (!howTo)
        {
            if (VoiceCommandClassifier.LooksLikeHelp(transcript))
                return (VoiceCommandClassifier.HelpReply, null);
            return null;
        }

        var stems = Fold(transcript)
            .Split(new[] { ' ', ',', '.', '?', '!', ';', ':', '-' }, StringSplitOptions.RemoveEmptyEntries)
            .Where(token => token.Length >= 3 && !HelpStopWords.Contains(token))
            .Select(token => token.Length > 4 ? token[..4] : token)
            .Distinct()
            .ToList();

        // Debt / month-close questions: lean toward the "Fechar mês" module and its debt-marking fields.
        var spoken = Fold(transcript);
        var debtTopic = stems.Contains("divi") || stems.Contains("marc") || stems.Contains("fech")
            || spoken.Contains("divida") || spoken.Contains("marcar") || spoken.Contains("fechamento");

        var bestScore = 0;
        string? bestText = null;
        string? bestRoute = null;
        foreach (var module in _help.Get().Modules)
        {
            var moduleScore = stems.Count(stem => Fold(module.Title).Contains(stem, StringComparison.Ordinal)) * 2;
            if (debtTopic && module.Key == "mes")
                moduleScore += 4;
            foreach (var field in module.Fields)
            {
                var name = Fold(field.Name);
                var description = Fold(field.Description);
                var own = stems.Count(stem => name.Contains(stem, StringComparison.Ordinal)) * 3
                    + stems.Count(stem => description.Contains(stem, StringComparison.Ordinal));
                if (own == 0)
                    continue;
                if (debtTopic)
                {
                    if (name.Contains("divid", StringComparison.Ordinal) || name.Contains("marcar", StringComparison.Ordinal)
                        || name.Contains("fechamento", StringComparison.Ordinal))
                        own += 4;
                    else if (description.Contains("divid", StringComparison.Ordinal) || description.Contains("marcar", StringComparison.Ordinal)
                        || description.Contains("fechamento", StringComparison.Ordinal))
                        own += 1;
                }
                var score = own + moduleScore;
                if (score <= bestScore)
                    continue;
                bestScore = score;
                bestText = field.Description;
                bestRoute = ModuleRoutes.GetValueOrDefault(module.Key);
            }
        }

        if (bestText is null)
            return (VoiceCommandClassifier.HelpReply, null);
        var route = VoiceCommandClassifier.IsAllowedRoute(bestRoute) ? bestRoute : null;
        return (SpokenShort(bestText), route);
    }

    private static string SpokenShort(string text)
    {
        var value = text.Trim();
        if (value.Length <= MaxSpokenHelpLength)
            return value;
        var head = value[..MaxSpokenHelpLength];
        var sentence = head.LastIndexOf(". ", StringComparison.Ordinal);
        if (sentence > 40)
            return head[..(sentence + 1)];
        var space = head.LastIndexOf(' ');
        return (space > 40 ? head[..space] : head).TrimEnd(',', ';', ':') + ".";
    }

    // ---- Account numbers ----

    private static AccountTopic TopicOf(string? transcript)
    {
        var text = Fold(transcript ?? string.Empty);
        if (text.Length == 0)
            return AccountTopic.None;
        if (text.Contains("patrimonio"))
            return AccountTopic.Patrimony;
        if (text.Contains("projeto"))
            return AccountTopic.Projects;
        if (text.Contains("mes fechado") || text.Contains("mes esta fechado") || text.Contains("mes ja fechou")
            || text.Contains("mes esta aberto") || text.Contains("mes aberto"))
            return AccountTopic.MonthClosed;
        if (text.Contains("orcamento") || text.Contains("previsto") || text.Contains("realizado") || text.Contains("planejado"))
            return AccountTopic.Budget;
        if (text.Contains("saldo"))
            return AccountTopic.Balance;
        if (text.Contains("resultado") || text.Contains("sobrou") || text.Contains("como esta meu mes") || text.Contains("como esta o mes"))
            return AccountTopic.Result;
        if (text.Contains("despesa") || text.Contains("gasto") || text.Contains("gastei"))
            return AccountTopic.Expense;
        if (text.Contains("renda") || text.Contains("receita") || text.Contains("recebi") || text.Contains("ganhei"))
            return AccountTopic.Income;
        return AccountTopic.None;
    }

    private static bool IsAccountQuestion(string? transcript)
        => !VoiceCommandClassifier.LooksLikeHowTo(transcript) && TopicOf(transcript) != AccountTopic.None;

    /// <summary>Reads the number from existing tenant-scoped services. Null when the transcript is not an account question.</summary>
    private async Task<string?> AnswerAccountAsync(string transcript, string? competenceYm, CancellationToken ct)
    {
        if (!IsAccountQuestion(transcript))
            return null;

        var topic = TopicOf(transcript);
        var ym = VoiceCommandClassifier.ReadCompetence(transcript, BrazilNow())
            ?? (Competence.IsValid(competenceYm) ? competenceYm! : Competence.TodayYm());
        var period = Period(ym);

        switch (topic)
        {
            case AccountTopic.Patrimony:
            {
                var summary = await _patrimony.GetSummaryAsync(ct);
                return $"Seu patrimônio líquido é {Money(summary.NetWorth)}, com ativos de {Money(summary.AssetsTotal)} e passivos de {Money(summary.LiabilitiesTotal)}.";
            }
            case AccountTopic.Projects:
            {
                var list = await _projects.ListAsync(ct);
                if (list.Count == 0)
                    return "Você ainda não tem projetos de vida.";
                var lines = list.Take(3)
                    .Select(p => $"{p.Name}, {Money(p.AccumulatedAmount)} de {Money(p.GoalAmount)}")
                    .ToList();
                var count = list.Count == 1 ? "1 projeto de vida" : $"{list.Count} projetos de vida";
                return $"Você tem {count}: {string.Join("; ", lines)}.";
            }
            case AccountTopic.MonthClosed:
            {
                var status = await _months.GetAsync(ym, ct);
                return status.IsClosed ? $"O mês {Period(ym, bare: true)} está fechado." : $"O mês {Period(ym, bare: true)} ainda está aberto.";
            }
            case AccountTopic.Budget:
            {
                var budget = await _budget.GetAsync(ym, ct);
                return $"{Capital(period)}, o orçamento previsto é {Money(budget.TotalPlanned)} e o realizado é {Money(budget.TotalActual)}.";
            }
        }

        var dashboard = await _dashboard.GetAsync(ym, ct);
        return topic switch
        {
            AccountTopic.Balance => $"O saldo das suas contas é {Money(dashboard.AccountsBalance)}.",
            AccountTopic.Result => $"{Capital(period)}, o resultado é {Money(dashboard.Result)}.",
            AccountTopic.Expense => $"{Capital(period)}, suas despesas somam {Money(dashboard.ExpenseTotal)}.",
            _ => $"{Capital(period)}, sua renda recebida é {Money(dashboard.ReceivedIncome)}.",
        };
    }

    private static string Money(decimal value)
        => value < 0
            ? "menos " + Math.Abs(value).ToString("C2", PtBr)
            : value.ToString("C2", PtBr);

    private static string Capital(string text)
        => text.Length == 0 ? text : char.ToUpper(text[0], PtBr) + text[1..];

    private static string Period(string ym, bool bare = false)
    {
        var date = DateTime.ParseExact(ym, "yyyy-MM", CultureInfo.InvariantCulture);
        var label = $"{MonthLabels[date.Month - 1]} de {date.Year}";
        if (bare)
            return label;
        return ym == Competence.TodayYm() ? "neste mês" : $"em {label}";
    }
}
