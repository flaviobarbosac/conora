using Conora.Domain.Catalog;
using Conora.Domain.Ports;

namespace Conora.Services;

/// <summary>Every outbound Conora e-mail. Preview and send use the same text.</summary>
public sealed record ConoraEmail(string Key, string Label, string Subject, EmailContent Content);

public static class ConoraEmailCatalog
{
    public const int LessonCount = 6;

    private const string PlayStoreUrl = "https://play.google.com/store/apps/details?id=br.com.conora.app";
    private const string AppStoreUrl = "https://apps.apple.com/br/app/id6825791102";

    public static IReadOnlyList<ConoraEmail> Previews(string web)
    {
        var root = Normalize(web);
        return
        [
            Welcome("Maria", $"{root}/app/"),
            Verify($"{root}/app/validar-email?token=exemplo&app=1"),
            Reset($"{root}/app/redefinir-senha?token=exemplo&app=1"),
            Trial("Maria", $"{root}/app/plano"),
            BudgetNudgeDay1("Maria", $"{root}/app/orcamento"),
            BudgetNudgeDay3("Maria", $"{root}/app/orcamento"),
            MilestoneAchieved("Maria", MilestoneCatalog.Ordered[1], 1, $"{root}/app/marcos"),
            HotmartRelease("Maria"),
            FamilyInvite("João", $"{root}/app/grupo/convite/exemplo", new DateTime(2026, 12, 7, 18, 0, 0, DateTimeKind.Utc)),
            FamilyJoined("Maria", "maria@exemplo.com"),
            FeedbackReply("Maria", "Raio-X", "Estamos vendo o que aconteceu nessa tela.", $"{root}/app/feedbacks?aberto=exemplo"),
            BudgetOwner("João", $"{root}/app/grupo/owner/exemplo"),
            DataReady($"{root}/app/meus-dados/exemplo", "07/12/2026"),
            Deletion(),
            Lesson(1, root),
            Lesson(2, root),
            Lesson(3, root),
            Lesson(4, root),
            Lesson(5, root),
            Lesson(6, root),
        ];
    }

    public static ConoraEmail? Find(string key, string web)
        => Previews(web).FirstOrDefault(email => email.Key == key);

    public static ConoraEmail Lesson(int step, string web)
    {
        var root = Normalize(web);
        return step switch
        {
            1 => Message(
                "uso-1",
                "Uso 1 · Como lançar",
                "Como lançar no Conora",
                "Lance por foto ou na mão.",
                "No Início, o círculo tem esses dois jeitos.",
                "No Início, o círculo tem a foto e o lápis.",
                ["Escolha um deles. O lançamento entra no mês."],
                [
                    new EmailStep("Foto", "Tire a foto de um comprovante. O Conora lê o valor."),
                    new EmailStep("Lápis", "Preencha o lançamento na mão."),
                ],
                "Abrir o Início",
                $"{root}/app/"),
            2 => Message(
                "uso-2",
                "Uso 2 · Onde ver o mês",
                "Onde ver o mês no Conora",
                "O mês inteiro fica no Raio-X.",
                "O que entrou, o que saiu e o que sobrou.",
                "Abra o Raio-X. Ali está o que entrou, o que saiu e o que sobrou.",
                ["Cada lançamento que você faz aparece no Raio-X. É a tela para olhar o mês, sem somar na mão."],
                [
                    new EmailStep("Abra o Raio-X", "O menu leva direto para essa tela."),
                    new EmailStep("Veja a renda e a despesa", "O detalhe do mês."),
                    new EmailStep("Olhe o que sobrou", "O saldo do mês fica na mesma tela."),
                ],
                "Abrir o Raio-X",
                $"{root}/app/raio-x"),
            3 => Message(
                "uso-3",
                "Uso 3 · O teto do mês",
                "O teto do mês no Conora",
                "O previsto é o limite do mês.",
                "O realizado é o que já aconteceu.",
                "Abra o Orçamento. O previsto é o limite. O realizado é o que já aconteceu.",
                ["O teto do mês fica no Orçamento. O previsto é até onde você quer ir. O realizado mostra o que já entrou."],
                [
                    new EmailStep("Abra o Orçamento", "O menu leva para o mês que está aberto."),
                    new EmailStep("Olhe o previsto", "Esse valor é o limite da categoria."),
                    new EmailStep("Compare com o realizado", "É o que já aconteceu neste mês."),
                ],
                "Abrir o Orçamento",
                $"{root}/app/orcamento"),
            4 => Message(
                "uso-4",
                "Uso 4 · Fechar o mês",
                "Fechar o mês no Conora",
                "Feche o mês quando ele acabar.",
                "O mês fica travado e o saldo final passa a ser o saldo inicial do mês seguinte.",
                "Quando o mês acaba, feche. O histórico fica como está.",
                ["Fechar trava a competência. Nada novo entra naquele mês. O saldo final passa a ser o saldo inicial do mês seguinte. Se precisar corrigir, reabra."],
                [
                    new EmailStep("Abra Fechar mês", "Escolha a competência."),
                    new EmailStep("Feche", "O mês deixa de aceitar lançamento novo."),
                    new EmailStep("Corrija só se precisar", "Reabrir pede um motivo."),
                ],
                "Abrir Fechar mês",
                $"{root}/app/mes"),
            5 => Message(
                "uso-5",
                "Uso 5 · Categoria que não usa",
                "Categoria que você não usa",
                "Inative a categoria que não faz parte da sua vida.",
                "Ela sai do dia a dia. O que já foi lançado continua no mês.",
                "Em Cadastros, Categorias, dá para inativar o que você não usa.",
                ["Uma categoria inativa sai das escolhas do dia a dia. O histórico dela permanece."],
                [
                    new EmailStep("Abra Categorias", "Fica em Cadastros."),
                    new EmailStep("Escolha a categoria", "A que não faz parte da sua vida."),
                    new EmailStep("Deixe inativa", "O interruptor Ativa / inativa faz isso."),
                ],
                "Abrir Categorias",
                $"{root}/app/categorias"),
            6 => Message(
                "uso-6",
                "Uso 6 · Outra pessoa no orçamento",
                "Outra pessoa no orçamento",
                "Convide alguém para acompanhar com você.",
                "Até a pessoa aceitar, nada muda.",
                "Em Membros, dá para convidar alguém para acompanhar.",
                ["Informe o e-mail e envie o convite. Enquanto a pessoa não aceitar, o orçamento segue só seu."],
                [
                    new EmailStep("Abra Membros", "Fica em Cadastros."),
                    new EmailStep("Informe o e-mail", "A pessoa entra no Conora com esse mesmo e-mail."),
                    new EmailStep("Espere o aceite", "Até lá, nada muda."),
                ],
                "Abrir Membros",
                $"{root}/app/membros"),
            _ => throw new ArgumentOutOfRangeException(nameof(step), step, "A série de uso tem seis e-mails."),
        };
    }

    public static ConoraEmail Welcome(string name, string homeUrl) => new(
        "boas-vindas",
        "Boas-vindas",
        "Bem-vindo ao Conora",
        new EmailContent(
            $"Bem-vindo ao Conora, {name}.",
            ["A organização da sua vida financeira começa aqui. Para aproveitar ao máximo, comece por estes três passos:"])
        {
            Preheader = "Bem-vindo ao Conora. A organização da sua vida financeira começa aqui.",
            Subtitle = "Sua vida financeira, com clareza. Sua conta já está pronta para uso.",
            Steps =
            [
                new EmailStep("Cadastre suas contas", "Banco, cartão e carteira em um só painel."),
                new EmailStep("Defina seu orçamento do mês", "Limites por categoria e alertas automáticos."),
                new EmailStep("Convide sua família", "Acompanhem metas e despesas juntos."),
            ],
            ActionLabel = "Acessar minha conta",
            ActionUrl = homeUrl,
        });

    public static ConoraEmail Verify(string link) => new(
        "validar-email",
        "Validar e-mail",
        "Valide seu e-mail no Conora",
        new EmailContent(
            "Confirme seu e-mail",
            [
                "Para criar sua conta no Conora, confirme este endereço clicando no botão abaixo.",
                "Sem essa validação a conta não é criada.",
            ])
        {
            Preheader = "Link válido por 10 minutos para criar sua conta Conora.",
            ActionLabel = "Validar e-mail",
            ActionUrl = link,
            Note = "O link expira em 10 minutos. Se você não pediu, ignore este e-mail.",
        });

    public static ConoraEmail Reset(string link) => new(
        "redefinir-senha",
        "Redefinir senha",
        "Redefinir senha do Conora",
        new EmailContent(
            "Defina sua senha",
            [
                "Recebemos um pedido para criar ou trocar a senha desta conta.",
                "O link vale também para quem entrou com Google ou Apple. A senha nova passa a funcionar junto com o botão que você já usa.",
            ])
        {
            Preheader = "Link para definir a senha da sua conta Conora. Vale por 30 minutos.",
            ActionLabel = "Definir senha",
            ActionUrl = link,
            Note = "O link expira em 30 minutos. Se você não pediu, ignore este e-mail.",
        });

    public static ConoraEmail Trial(string name, string planUrl) => new(
        "degustacao",
        "Degustação acaba amanhã",
        "Sua degustação no Conora termina amanhã",
        new EmailContent(
            $"{name}, sua degustação termina amanhã.",
            [
                "Falta um dia para o fim da sua degustação no Conora.",
                "Assinando agora, você continua com o orçamento, os lançamentos e o mês que já começou a organizar.",
                "Sem a assinatura, o acesso se encerra quando a degustação terminar. A gente adoraria que você seguisse.",
            ])
        {
            Preheader = "Assine e continue de onde você parou.",
            Subtitle = "Vivendo bem o presente, planejando um futuro melhor.",
            ActionLabel = "Assinar o Conora",
            ActionUrl = planUrl,
        });

    public static ConoraEmail BudgetNudgeDay1(string name, string budgetUrl) => new(
        "orcamento-dia-1",
        "Dia 1 · Monte o orçamento",
        "Monte o orçamento do mês no Conora",
        new EmailContent(
            $"{name}, o próximo passo é o orçamento.",
            [
                "Você já entrou no Conora. Agora vale montar o previsto do mês: o teto de cada categoria.",
                "Leva poucos minutos. Com o orçamento pronto, o Raio-X e os alertas passam a fazer sentido.",
            ])
        {
            Preheader = "Monte o previsto do mês. É o passo que organiza o resto.",
            Subtitle = "Vivendo bem o presente, planejando um futuro melhor.",
            ActionLabel = "Abrir o Orçamento",
            ActionUrl = budgetUrl,
        });

    public static ConoraEmail BudgetNudgeDay3(string name, string budgetUrl) => new(
        "orcamento-dia-3",
        "Dia 3 · Ainda sem orçamento",
        "Seu orçamento ainda não está montado",
        new EmailContent(
            $"{name}, o orçamento ainda está em branco.",
            [
                "Já se passaram alguns dias. Sem o previsto do mês, o Conora não consegue te avisar quando uma categoria aperta.",
                "Abra o Orçamento, coloque o teto nas categorias que importam e siga o mês com clareza.",
            ])
        {
            Preheader = "Ainda dá tempo de montar o orçamento nesta degustação.",
            Subtitle = "Vivendo bem o presente, planejando um futuro melhor.",
            ActionLabel = "Montar o Orçamento",
            ActionUrl = budgetUrl,
        });

    public static ConoraEmail MilestoneAchieved(
        string name,
        MilestoneDefinition highest,
        int count,
        string milestonesUrl)
    {
        var headline = MilestoneNoticeCopy.Headline(highest);
        var paragraphs = new List<string> { MilestoneNoticeCopy.Achievement(highest) };
        if (count > 1)
            paragraphs.Add($"Desta vez vieram {count} marcos de uma vez. Todos estão na sua jornada.");

        var next = MilestoneNoticeCopy.Next(highest);
        paragraphs.Add(next is null
            ? "Você completou todos os marcos do Conora. Cada passo dessa jornada foi seu."
            : $"O próximo marco é {next.Title}. Quando você conseguir, a gente comemora junto: mais um passo seu pro controle da sua vida financeira.");

        return new(
            "marco",
            "Marco conquistado",
            $"{headline}: {highest.Title}",
            new EmailContent($"{name}, o {MilestoneNoticeCopy.Ordinal(MilestoneNoticeCopy.Position(highest.Key))} marco é seu.", paragraphs)
            {
                Preheader = $"{highest.Title}. Veja a sua conquista no Conora.",
                Subtitle = "Vivendo bem o presente, planejando um futuro melhor.",
                ActionLabel = "Ver a sua conquista",
                ActionUrl = milestonesUrl,
            });
    }

    public static ConoraEmail HotmartRelease(string name) => new(
        "hotmart",
        "Conora liberado",
        "Seu Conora está liberado",
        new EmailContent(
            $"{name}, o Conora está liberado para você.",
            [
                "Noventa e oito dias depois da sua compra na Hotmart, o aplicativo está pronto para baixar.",
                "Entre com o mesmo e-mail da compra. Sua conta de aluno abre com 90 dias no Conora.",
                "Vivendo bem o presente, planejando um futuro melhor.",
            ])
        {
            Preheader = "Seu Conora de aluno está liberado na App Store e no Google Play.",
            Subtitle = "Vivendo bem o presente, planejando um futuro melhor.",
            Steps =
            [
                new EmailStep("Baixe o aplicativo", "App Store no iPhone ou Google Play no Android."),
                new EmailStep("Entre com este e-mail", "É o mesmo endereço que você usou na Hotmart."),
                new EmailStep("Comece pelo hoje", "Registre o que entrou e o que saiu. O resto do mês se organiza em cima disso."),
            ],
            Links =
            [
                new EmailLink("Baixar na App Store", AppStoreUrl),
                new EmailLink("Baixar no Google Play", PlayStoreUrl),
            ],
            Note = "O acesso de aluno vale 90 dias a partir da sua conta no Conora.",
        });

    public static ConoraEmail FamilyInvite(string inviterName, string link, DateTime expiresAtUtc) => new(
        "convite-grupo",
        "Convite para o grupo",
        $"{inviterName} convidou você para o grupo no Conora",
        new EmailContent(
            $"{inviterName} convidou você",
            [
                $"{inviterName} convidou você para compartilhar o orçamento familiar no Conora.",
                "Abra o link na loja do app (Google Play ou App Store), assine o plano do grupo se ainda não tiver, e depois aceite o convite com este mesmo e-mail.",
                "Se você já paga o Individual sozinho, o aceite cancela essa cobrança para não pagar em dobro.",
            ])
        {
            Preheader = "Convite para o grupo familiar no Conora — abre a loja.",
            ActionLabel = "Abrir loja e aceitar",
            ActionUrl = link,
            Note = $"O convite vale até {expiresAtUtc:dd/MM/yyyy HH:mm} UTC.",
        });

    public static ConoraEmail FamilyJoined(string memberName, string memberEmail) => new(
        "entrou-grupo",
        "Pessoa entrou no grupo",
        $"{memberName} entrou no seu grupo no Conora",
        new EmailContent(
            $"{memberName} entrou no grupo",
            [$"{memberName} ({memberEmail}) aceitou seu convite e agora faz parte do grupo familiar no Conora."])
        {
            Preheader = "Novo membro no grupo familiar.",
        });

    public static ConoraEmail FeedbackReply(string name, string module, string reply, string link)
    {
        var lines = reply
            .Replace("\r\n", "\n")
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var paragraphs = new List<string> { $"{name}, há um retorno sobre {module}." };
        paragraphs.AddRange(lines.Length == 0 ? [reply] : lines);
        return new(
            "feedback-resposta",
            "Resposta ao feedback",
            "Há uma resposta ao seu feedback no Conora",
            new EmailContent("Resposta ao seu feedback", paragraphs)
            {
                Preheader = "Você recebeu um retorno no Conora.",
                ActionLabel = "Abrir no aplicativo",
                ActionUrl = link,
            });
    }

    public static ConoraEmail BudgetOwner(string fromName, string link) => new(
        "responsavel-orcamento",
        "Responsável pelo orçamento",
        $"{fromName} convidou você para ser a responsável pelo orçamento no Conora",
        new EmailContent(
            "Convite para cuidar do orçamento",
            [
                $"{fromName} convidou você para ser a responsável pela edição do orçamento da família.",
                "Você precisa aceitar. Até lá, nada muda.",
                "Se aceitar, o previsto deste mês em diante é copiado para a sua conta e você pode editar. O orçamento de quem enviou fica somente leitura.",
                "Se recusar ou não responder, nada muda e o orçamento segue como estava.",
                "A assinatura continua com quem paga.",
            ])
        {
            Preheader = "Você recebeu um convite para ser a pessoa responsável pelo orçamento. Precisa aceitar.",
            ActionLabel = "Aceitar",
            ActionUrl = link,
            Note = "Se você não responder, nada muda. O convite vale por 7 dias. A assinatura continua com quem paga.",
        });

    public static ConoraEmail DataReady(string downloadUrl, string expiresLocal) => new(
        "dados-prontos",
        "Dados prontos",
        "Seus dados do Conora estão prontos",
        new EmailContent(
            "Exportação de dados",
            [
                "Sua planilha com os dados do Conora foi gerada e está pronta para download.",
                $"Seu arquivo estará disponível até {expiresLocal} e será excluído após essa data.",
                "O link abaixo funciona uma única vez. Depois do primeiro download ele expira.",
            ])
        {
            Preheader = "Sua exportação LGPD está pronta para download.",
            ActionLabel = "Baixar meus dados",
            ActionUrl = downloadUrl,
            Note = $"Disponível até {expiresLocal}. Link de uso único.",
        });

    public static ConoraEmail Deletion() => new(
        "exclusao",
        "Exclusão de dados",
        "Exclusão de dados",
        new EmailContent("Exclusão de dados", ["Seu pedido de exclusão foi registrado."])
        {
            Preheader = "Pedido de exclusão registrado no Conora.",
        });

    private static ConoraEmail Message(
        string key,
        string label,
        string subject,
        string title,
        string subtitle,
        string preheader,
        IReadOnlyList<string> paragraphs,
        IReadOnlyList<EmailStep> steps,
        string actionLabel,
        string actionUrl)
        => new(key, label, subject, new EmailContent(title, paragraphs)
        {
            Preheader = preheader,
            Subtitle = subtitle,
            Steps = steps,
            ActionLabel = actionLabel,
            ActionUrl = actionUrl,
        });

    private static string Normalize(string web)
        => string.IsNullOrWhiteSpace(web) ? "https://conora.com.br" : web.TrimEnd('/');
}
