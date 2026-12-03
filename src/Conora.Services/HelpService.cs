using Conora.Services.Contracts;

namespace Conora.Services;

/// <summary>Static help center content: onboarding steps, glossary and per-module field guide.</summary>
public sealed class HelpService
{
    private static readonly IReadOnlyList<HelpStepResponse> Steps =
    [
        new(1, "diagnosticar", "Diagnosticar",
            "Descubra para onde seu dinheiro vai hoje. Informe a renda bruta, o INSS e o IR para ver a renda gastável do mês. Sem esse dado, o Conora não inventa a sua renda."),
        new(2, "organizar", "Organizar",
            "Cadastre suas contas, cartões e as categorias (Orçamento e Patrimônio). Cada centavo precisa ter um lugar — o que não estiver no plano não entra no Raio-X."),
        new(3, "planejar", "Planejar",
            "Em Orçamento, defina o planejado do mês (simples ou detalhado). O Raio-X só acompanha previsto × realizado do que você planejou e lançou."),
        new(4, "registrar", "Registrar",
            "Lance receitas e despesas no dia a dia. A movimentação é a única fonte da verdade: o que não for lançado não aparece nos totais nem no fechamento."),
        new(5, "acompanhar", "Acompanhar",
            "No Raio-X, abra as contas sintéticas e os grupos para ver totais e lançamentos. Os alertas avisam aos 70%, aos 100% e quando o limite é ultrapassado — com base no que você registrou."),
        new(6, "corrigir", "Corrigir",
            "Ajuste o orçamento do mês aberto quando a realidade mudar. Ao fechar o mês, marque nas Contas em aberto o que é dívida (o restante continua sobra) e trave o histórico. Sem fechar e sem marcar, a dívida não nasce sozinha."),
        new(7, "construir", "Construir",
            "Crie projetos com prazo e início do rateio. O Conora gera a parcela sugerida no orçamento até o prazo — depois disso, o aporte é você quem lança.")
    ];

    private static readonly IReadOnlyList<HelpTermResponse> Glossary =
    [
        new("renda-gastavel", "Renda gastável",
            "Valor que realmente chega para usar no mês: renda bruta menos INSS e IR. O dízimo não é descontado da renda; é despesa em Contribuições/Doações."),
        new("renda-bruta-liquida", "Renda bruta × líquida",
            "Bruta é o total antes dos descontos oficiais. Líquida (ou gastável) é o que sobra depois de INSS e IR no diagnóstico. No orçamento, use a líquida para planejar o mês."),
        new("competencia", "Competência",
            "Mês de referência no formato ano-mês (ex.: 2026-10). Orçamento, Raio-X, lançamentos e diagnóstico usam a competência."),
        new("competencia-caixa", "Competência × caixa",
            "Competência: o mês em que a conta entra no planejamento e nos relatórios. Caixa: o dia em que o dinheiro sai ou entra no banco. O Conora trabalha por competência — uma compra no cartão entra no mês da fatura, não no dia do gasto."),
        new("conta-bancaria-app", "Conta bancária no app",
            "Identifica de onde saiu ou para onde foi o lançamento. Não é extrato nem saldo do banco. O número mostrado no app é o acumulado dos lançamentos no Conora, por competência."),
        new("raio-x", "Raio-X",
            "Visão do mês: previsto, realizado e % do previsto. No topo, Total de despesas soma o que já foi gasto, antes do Gastável. O clique desce a cadeia até o item lançado."),
        new("orcamento-cadastro", "Orçamento (cadastro)",
            "Tela para informar o valor planejado de cada conta, salvar, copiar o mês anterior e ver o ano."),
        new("inicio-rateio", "Início do rateio",
            "Primeira competência em que o projeto entra no orçamento. Padrão: mês seguinte. Pode ser qualquer mês entre o atual e o prazo."),
        new("parcela-sugerida", "Parcela sugerida",
            "Meta dividida pelos meses do início do rateio até o prazo (inclusive). Esse valor vira uma linha de orçamento em cada mês."),
        new("horizonte", "Horizonte",
            "Curto, médio ou longo prazo. Vem da categoria (grupo pai), não de um campo no projeto."),
        new("planejado", "Planejado",
            "Quanto você pretende gastar (ou investir) naquela linha no mês."),
        new("realizado", "Realizado",
            "Quanto já foi gasto ou lançado. Nasce só de lançamentos e compras no cartão, nunca de digitação direta no Raio-X."),
        new("essencial", "Essencial",
            "Gastos sem os quais a vida do mês não funciona (moradia, transporte, saúde, etc.). A reserva usa esse marcador."),
        new("social", "Social",
            "Gastos de convivência e escolha (lazer, vestuário, assinaturas). São os primeiros a ajustar quando o mês aperta."),
        new("investimento", "Investimento (bloco)",
            "Linhas de curto, médio e longo prazo no orçamento (reserva, consórcio, previdência)."),
        new("projeto-de-vida", "Projeto de vida",
            "Objetivo com valor original, valor atualizado, prazo e início do rateio. O valor atualizado é o original menos os lançamentos de receita na categoria. Vários projetos podem usar a mesma conta."),
        new("tenant", "Sua conta (isolamento)",
            "Cada pessoa tem login e dados próprios. Contas bancárias, cartões e lançamentos são individuais. No grupo familiar, só algumas telas mostram a soma dos dois — sem misturar o dinheiro de cada um."),
        new("grupo-familiar", "Grupo familiar",
            "Vínculo entre duas contas Conora (ex.: casal). Serve para ver orçamento, início e relatórios somados. Não cria conta bancária compartilhada nem permite editar o lançamento do outro."),
        new("alerta-70", "Alertas 70% / 100%",
            "Abaixo de 70% está ok; de 70% a 99% atenção; 100% no limite; acima estourou. Planejado zero com gasto conta como estourou."),
        new("escopo-familia", "Escopo Família (categoria)",
            "Conta do plano marcada como Família. Entra no Raio-X e no Orçamento da visão consolidada do casal. É o padrão ao criar categoria (modelo Família-primeiro)."),
        new("escopo-pessoal", "Escopo Pessoal (categoria)",
            "Conta do plano só sua. Não entra no consolidado familiar. Use quando aquele gasto ou receita não deve aparecer na visão do outro membro."),
        new("familia-primeiro", "Família-primeiro",
            "O Conora assume Família como padrão: categorias novas nascem Família; Orçamento e Raio-X abrem na visão Família. Pessoal é a exceção (opt-out), não a regra."),
        new("responsavel-orcamento", "Responsável pelo orçamento",
            "No grupo familiar, só essa pessoa edita o planejado consolidado e convida novos membros. Quem está sozinho convida e edita o próprio orçamento. Se transferir a responsabilidade e sair, quem assumiu passa a convidar."),
        new("emails-conora", "Autorizar recebimento de e-mails",
            "Preferência em Configurações, Ritmo, caixa Comunicação. Ligado por padrão. Ligado: você recebe avisos e convites. Desligado: o Conora para de enviar e-mails do sistema. Bounce ou reclamação do provedor continua protegendo o endereço."),
        new("visao-familia-pessoal", "Visão Família / Pessoal",
            "Seletor em Orçamento e Raio-X quando você está em grupo. Família (consolidado) soma o que for de escopo Família; Pessoal mostra só as suas contas marcadas como Pessoal."),
        new("onboarding", "Onboarding (jornada Raio X)",
            "Passos iniciais após o cadastro: diagnosticar, organizar, planejar, registrar, acompanhar, corrigir e construir. Concluir marca a jornada como feita na conta."),
        new("nada-escapa", "Nada escapa — com a sua parte",
            "O Conora guarda e soma o que você cadastra, lança, marca e fecha. Conta, cartão, lançamento, dívida do fechamento, patrimônio e projeto só entram quando você faz a sua parte. O app não inventa movimento nem dívida sozinho."),
        new("divida", "Dívida",
            "Valor em aberto que você ainda deve. No Conora há dois lugares: Passivo no Patrimônio (empréstimo, financiamento, cartão como dívida cadastrada) e dívida do fechamento (conta do orçamento que ficou sem pagar no mês). As duas entram no Raio-X; a do fechamento também aparece como “dívidas em aberto” no mês seguinte."),
        new("divida-fechamento", "Dívida do fechamento",
            "Ao fechar o mês, o Conora lista o previsto sem lançamento (contas em aberto). Você marca o que é dívida. O marcado vira dívida nova e segue em aberto no Raio-X. O que ficar sem marca continua sobra e não vira dívida. Sem marcar nada, nada daquela lista vira dívida."),
        new("sobra-fechamento", "Sobra no fechamento",
            "No Fechar mês, conta do orçamento com previsto e sem lançamento que você não marcou como dívida. Não entra em dívidas em aberto. Só o que você marcar como dívida passa para o mês seguinte como em aberto."),
        new("previsto-sem-lancamento", "Previsto sem lançamento",
            "Linha do orçamento com valor planejado e realizado zero (ou abaixo do planejado, no em aberto). No fechamento aparece em Contas em aberto para você decidir: dívida ou sobra."),
        new("passivo", "Passivo (patrimônio)",
            "Categoria de Patrimônio para o que você deve: financiamento, empréstimo, cartão como dívida. Cadastre o item em Cadastros → Patrimônio com a categoria Passivo e o valor atual. O tipo Ativo/Passivo vem da categoria, não de um seletor no formulário."),
        new("ativo", "Ativo (patrimônio)",
            "Categoria de Patrimônio para o que você tem: imóvel, carro, investimento. Cadastre em Cadastros → Patrimônio com a categoria Ativo e o valor atual."),
        new("patrimonio-liquido", "Patrimônio líquido",
            "Soma dos ativos menos soma dos passivos. Aparece no Início e no Raio-X. Não é conta bancária: é o resultado do que você tem e do que deve."),
        new("ian-clara", "Ian e Clara",
            "Companheiros de voz do Conora. Em Configurações → Ritmo, ligue a voz. No Início, escolha o personagem e fale o nome (Ian ou Clara) ou toque no rosto. Eles abrem telas, lançam, leem números da sua conta e explicam como fazer com o texto desta Central de ajuda. Só tratam desta conta."),
        new("voz-conora", "Voz no Conora",
            "Preferência em Configurações → Ritmo. Desligada por padrão. Ligada: arco de voz no Início e microfone. “Confirmar lançamento por voz” (só aparece com a voz ligada) pede um sim antes de gravar o lançamento falado."),
        new("whatsapp-vinculo", "Vínculo do WhatsApp",
            "Em Configurações → WhatsApp, toque em Abrir WhatsApp. A mensagem já vem com um código desta conta. Envie no aparelho. Depois disso, o número fica vinculado e dá para lançar por mensagem. Só este celular e esta conta."),
        new("aporte-projeto", "Aporte no projeto",
            "Lançamento de receita na categoria do projeto de vida. Reduz o valor atualizado (meta menos o que já entrou). Se a categoria tem mais de um projeto, escolha qual antes de salvar.")
    ];

    private static readonly IReadOnlyList<HelpModuleResponse> Modules =
    [
        new("membros", "Grupo familiar — vincular, orçamento e desvincular",
            "Cada usuário tem a própria conta Conora. O grupo une a visão consolidada (Família-primeiro); os registros de cada um continuam separados. Lançamentos e contas bancárias nunca se misturam.",
            [
                new("Visão geral", "Vocês são duas contas independentes. Cada um lança na própria conta, no próprio cartão e nas próprias contas do plano. O grupo não mistura saldos nem deixa um editar o lançamento do outro."),
                new("Modelo Família-primeiro", "Categorias novas nascem com escopo Família. Orçamento e Raio-X abrem na visão Família (consolidado). Marque como Pessoal só o que não deve entrar na soma do casal."),
                new("O que fica pessoal", "Contas bancárias, cartões, lançamentos, diagnóstico de renda, WhatsApp, importação, perfil e preferências (tema, e-mails, ritmo). Só você vê e altera."),
                new("O que fica em comum (visão somada)", "Início (totais do mês), Raio-X e Orçamento na visão Família, relatórios do mês — somam o que for de escopo Família. Projetos de vida podem ser pessoais ou do grupo."),
                new("Responsável pelo orçamento", "Quem cria o grupo (ou quem recebe a transferência) é o responsável. Só essa pessoa edita o planejado consolidado e convida gente nova. Sem grupo (sozinho), você convida e edita o próprio orçamento."),
                new("Transferir responsabilidade", "Em Membros, o responsável pode pedir transferência ao outro. O outro precisa aceitar. Ao aceitar, passa a ser quem convida e edita o orçamento. Convites ainda abertos do responsável anterior são cancelados. Enquanto a transferência estiver pendente, dá para cancelar."),
                new("Como vincular (convidar)", "Só o responsável pelo grupo convida. Abra Cadastros → Membros, informe o e-mail e envie. A pessoa precisa entrar no Conora com esse e-mail. Se o responsável sair depois de transferir, quem assumiu é quem convida. Com a voz ligada, dá para pedir ao Ian ou à Clara para convidar pelo e-mail; eles repetem o e-mail e só enviam depois de um sim."),
                new("Como aceitar o convite", "A pessoa abre o link do e-mail, entra com a conta do e-mail convidado e confirma. O vínculo é criado; quem convidou recebe aviso no app e, se habilitado, e-mail."),
                new("Regras do convite", "O link é de uso único, com prazo, preso ao e-mail convidado. Outro e-mail não entra. Se expirar ou for cancelado, envie outro. Segundo clique no mesmo link informa que já está no grupo."),
                new("Como desvincular (sair)", "Em Membros, use Sair do grupo. Seu orçamento e telas voltam a ser só seus. O grupo se encerra para os dois. Projetos do grupo ficam com quem criou."),
                new("Como desvincular (remover o outro)", "Quem está no grupo pode Remover o outro membro. O efeito é o mesmo: o grupo acaba."),
                new("Cancelar convite pendente", "Se o outro ainda não aceitou, cancele o convite em Membros. O link deixa de valer."),
                new("Nome de exibição", "Em Perfil (menu da conta) ou em Membros: como você aparece no grupo e nos avisos."),
                new("Uma pessoa, um grupo", "Cada conta fica em um grupo por vez. Aceitar outro convite não cria segundo grupo paralelo."),
                new("Exclusão de conta (LGPD)", "Se você for o responsável pelo orçamento e ainda houver outro membro ativo, o Conora pede para transferir a responsabilidade ou encerrar o grupo antes de excluir a conta.")
            ]),

        new("inicio", "Início",
            "Painel do mês: pizzas de renda e despesa, comparação em barra, e os blocos Orçamento, Patrimônio e Projetos de vida. Em grupo familiar, os totais somam o que for de escopo Família (modelo Família-primeiro). Os números são só do que você já lançou e cadastrou.",
            [
                new("Sua parte", "O Conora não deixa escapar o que entrou no app: lançamento, orçamento, dívida marcada no fechamento, bem, passivo e projeto. A sua parte é cadastrar, lançar, marcar dívida ao fechar e acompanhar. Sem isso, a tela fica vazia ou incompleta — e isso é esperado."),
                new("Renda e despesa", "Duas pizzas com legenda: detalhamento da renda e da despesa realizadas no mês."),
                new("Comparativo", "Barra horizontal com o total de renda frente ao total de despesa."),
                new("Visão macro", "Três blocos: orçamento (previsto × realizado), patrimônio (ativo e passivo) e projetos de vida (horizontes)."),
                new("Grupo familiar", "Com vínculo ativo, os totais refletem a visão consolidada (categorias Família). Contas Pessoal do outro membro não entram na sua soma."),
                new("Projetos de vida", "Três barras: verde curto, amarelo médio, azul longo. Vermelho só quando o acumulado passa a meta (Acima da meta). Clique abre a lista filtrada."),
                new("Alertas", "Avisos de orçamento, limite de cartão e mês negativo. Toque no sino para ler; ao abrir, os não lidos são marcados."),
                new("Como lançar", "No círculo do Início há dois jeitos: foto do comprovante e lançamento manual, no lápis. A foto lê o valor. O lápis abre o lançamento para preencher na mão."),
                new("Como falar com o Ian ou a Clara", "Em Configurações → Ritmo, ligue a voz. No Início escolha o personagem. Fale “Ian” ou “Clara” (ou toque no rosto) e diga o pedido. Sem o nome, a conversa da sala não vira comando. Desligada a voz, o arco de microfone some; o retrato continua."),
                new("O que eles fazem", "Abrir telas, lançar despesa ou receita, registrar orçamento, dizer números da sua conta (saldo, renda, despesa, previsto × realizado), explicar como fazer (texto desta ajuda) e, com um sim falado, fechar o mês, repetir ou desfazer o último lançamento por voz, ou convidar o cônjuge pelo e-mail. “Feche o Conora” encerra o app.")
            ]),

        new("lancamentos", "Lançamentos",
            "Registra o movimento do dia a dia. É a fonte do realizado no Raio-X. Sem lançamento, o gasto ou a receita não entram em lugar nenhum do Conora.",
            [
                new("Sua parte", "Toda movimentação que importa precisa ser lançada (na mão, por foto, por voz ou pelo WhatsApp). O Conora soma e alerta; ele não cria lançamento sozinho."),
                new("Tipo", "Despesa, renda, transferência ou contribuição. Projeto de vida só entra em receita."),
                new("Valor", "Valor do lançamento, sempre com duas casas decimais."),
                new("Data", "Dia em que a movimentação ocorreu."),
                new("Descrição", "Texto livre que identifica o lançamento."),
                new("Conta bancária", "Conta de onde sai ou para onde entra o dinheiro."),
                new("Conta de destino", "Só em transferência: conta que recebe."),
                new("Conta do plano", "Busca e agrupa por seção e grupo. O lançamento entra na conta analítica."),
                new("Insert (web)", "No computador, Insert abre o formulário de novo lançamento. Não vale no app nativo. Não dispara se o foco estiver em um campo de texto."),
                new("Editar", "Clique na linha de despesa, renda ou transferência para abrir o formulário preenchido. Salvar grava; Cancelar (ou Fechar) descarta o rascunho. O tipo não muda na edição."),
                new("Excluir", "Lixeira vermelha. Pede confirmação."),
                new("Competência", "Mês em que o lançamento entra no orçamento e nos relatórios."),
                new("Foto do comprovante", "No círculo do Início, use a câmera. O Conora lê valor e data; você confirma categoria e conta antes de gravar."),
                new("Lançamento e dívida", "Ao lançar no mês atual, o app pode perguntar se o valor é dívida ou se quita dívidas em aberto. Marque as dívidas na ordem do rateio quando for quitação."),
                new("Como filtrar por categoria e mês", "Em Lançamentos, escolha a competência e a conta do plano. A lista mostra só aquele período e aquela categoria. Dá para comparar dois meses abrindo um de cada vez.")
            ]),

        new("raio-x", "Raio-X",
            "Listagem do mês na ordem das categorias. Só visão — o cadastro do planejado fica em Orçamento. Padrão: visão Família quando você está em grupo.",
            [
                new("Indicadores", "No topo: saldo inicial, renda, descontos sobre a renda, Total de despesas, gastável e saldo do mês. Total de despesas é a soma do que já foi gasto no período e fica antes do Gastável. Toque nos do meio destaca a seção na lista."),
                new("Visão Família / Pessoal", "Com grupo ativo, o seletor Visão aparece. Família (consolidado) é o padrão e mostra o plano Família-primeiro. Pessoal filtra só as suas categorias de escopo Pessoal."),
                new("Patrimônio", "Card com ativo, passivo e patrimônio líquido (resultado, não conta)."),
                new("Projetos de vida", "Quanto foi separado no período, com atalho para Projetos."),
                new("Período", "Arraste de 1 a 24 meses até a competência escolhida."),
                new("Estado inicial", "Só o primeiro nível: Renda, Despesa e Patrimônio."),
                new("Navegar", "Clique desce a cadeia de contas. Só o item lançado (lançamento, projeto ou patrimônio) abre a tela de registro."),
                new("Totais", "Cada linha soma as contas de baixo."),
                new("% do previsto", "Com orçamento, mostra o progresso. Sem orçamento lançado, aparece 0% em amarelo. Legenda: Amarelo = sem orçamento lançado."),
                new("Dívidas em aberto", "Depois do fechamento, as categorias com dívida marcada aparecem destacadas. O total em aberto soma o que ainda não foi quitado. Atalho comum após Fechar mês: Ver dívidas no Raio-X."),
                new("Sem categorias na visão", "Se a visão filtrada não tiver contas (ex.: Pessoal sem nenhuma marcada), a lista fica vazia — não fica carregando sem fim.")
            ]),

        new("orcamento", "Orçamento",
            "Cadastro do planejado do mês. Modelo Família-primeiro: abre na visão Família; Pessoal é opt-out.",
            [
                new("Renda gastável", "Soma dos líquidos do diagnóstico do mês (base do percentual dos blocos)."),
                new("Renda", "Também recebe valor planejado, além das despesas e dos outros blocos."),
                new("Visão Família / Pessoal", "Em grupo, use o seletor Visão. Família (consolidado) lista categorias de escopo Família. Pessoal lista só as suas privadas. Sozinho, o orçamento é o seu plano (padrão Família nas categorias)."),
                new("Quem pode editar", "Sozinho: você edita normalmente. Em grupo: só o responsável pelo orçamento grava o planejado consolidado. Se não for o responsável, os campos ficam bloqueados."),
                new("Lista vazia", "Se não houver categoria na visão escolhida, aparece mensagem clara (não um carregamento infinito). Em Pessoal: \"Nenhuma categoria pessoal…\". Em Família: \"Nenhuma categoria para montar o orçamento.\""),
                new("Contas", "Cada conta analítica, na ordem do plano: seções fixas e, dentro delas, grupos e itens em ordem alfabética. Grupos começam fechados."),
                new("Busca", "Filtra a lista pelo nome da conta e abre o ramo encontrado."),
                new("% do previsto", "Sem valor planejado, mostra 0% em amarelo. Legenda: Amarelo = sem orçamento lançado."),
                new("Salvar", "Grava os valores planejados da competência. Cancelar descarta o rascunho. Um aviso confirma quando gravou. Dados só persistem ao Salvar — sair com alterações pede confirmação."),
                new("Copiar mês anterior", "Traz os planejados do mês passado. Pergunta antes de sobrescrever (pode copiar só contas vazias)."),
                new("Repetir", "Na visão do ano da conta: copia o previsto cheio para os meses seguintes."),
                new("Parcelar", "Na visão do ano da conta: divide o valor total a partir deste mês."),
                new("Visão do ano", "Planejado e realizado de janeiro a dezembro. Toque no nome da conta.")
            ]),

        new("contas", "Contas",
            "Contas bancárias. Cada pessoa cadastra e vê só as suas, mesmo em grupo familiar.",
            [
                new("Descrição", "Nome da conta no app (ex.: BB salário, Banestes casa)."),
                new("Tipo de conta", "Corrente, poupança ou investimento."),
                new("Banco", "Código COMPE da instituição (ex.: 001 Banco do Brasil, 021 Banestes)."),
                new("Agência", "Número da agência."),
                new("Número da conta", "Número da conta sem o dígito."),
                new("Dígito verificador", "Dígito da conta."),
                new("Saldo atual", "Atualizado pelos lançamentos."),
                new("Arquivar", "Esconde a conta sem apagar o histórico.")
            ]),

        new("cartoes", "Cartões",
            "Cartões de crédito, compras parceladas e faturas. Pessoal de cada usuário.",
            [
                new("Nome", "Identificação do cartão."),
                new("Limite", "Limite total do cartão."),
                new("Dia de fechamento", "Dia em que a fatura fecha."),
                new("Dia de vencimento", "Dia de pagamento da fatura."),
                new("Conta de pagamento", "Conta usada ao pagar a fatura."),
                new("Compra", "Valor, data, parcelas, conta do plano e descrição."),
                new("Parcelas da compra", "Divide a compra na fatura mês a mês."),
                new("Fatura", "Total do mês; pagar gera lançamento de pagamento (não conta como despesa de novo).")
            ]),

        new("categorias", "Categorias",
            "Orçamento (o que entra e sai no mês) e Patrimônio (o que você tem e o que deve). O lançamento entra na categoria analítica; as de cima só somam. Escopo Família ou Pessoal define o que entra no consolidado.",
            [
                new("Tipo", "Combo selecionável (Orçamento, Essencial, Cuidados pessoais…). Digite para achar e filtre a árvore."),
                new("Buscar", "Campo ao lado do tipo: digite o nome (aluguel, salário…) para achar a categoria."),
                new("Numeração", "Número só de tela (1, 1.1, 2.1), gerado pelo sistema. Você não edita. Criar ou excluir renumera os irmãos. Não altera lançamentos."),
                new("Categoria sintética", "Orçamento, Despesa, Patrimônio e os grupos (Habitação, Curto prazo…). Não recebem valor."),
                new("Categoria analítica", "Linha que recebe o lançamento (Salário, Aluguel…)."),
                new("Padrão", "Categoria do sistema: não renomeia nem exclui. Contas do plano padrão também seguem o modelo Família-primeiro."),
                new("Sua categoria", "Analítica que você cria sob Renda, Descontos sobre renda, Projetos de vida, Essencial, Social, Ativo ou Passivo. Nova categoria nasce com escopo Família."),
                new("Plano compartilhado", "No grupo o plano de categorias é o mesmo para todos. Só o responsável pelo orçamento cria, renomeia ou exclui."),
                new("Sob análise", "Quando alguém entra no grupo, o que for novo no plano dela vai para o responsável marcar Aceitar ou Recusar. Enquanto isso, não entra em lançamento nem relatório."),
                new("Aceitar", "A categoria entra no plano e é copiada para quem ainda não tem."),
                new("Recusar", "Remove a categoria do responsável e de quem trouxe (soft delete)."),
                new("Desativar", "Tira a categoria dos seletores e mantém o histórico.")
            ]),

        new("projetos", "Projetos de vida",
            "Metas com prazo, início do rateio e conta do plano. Pessoal ou do grupo familiar. A receita nessa conta exige o projeto vinculado. O rateio é gravado no orçamento na criação.",
            [
                new("Como cadastrar um projeto", "Abra Cadastros → Projetos de vida → Novo projeto. Informe nome, categoria (conta de Projetos de vida), escopo (Pessoal ou Família se estiver em grupo), meta em R$, prazo (mês) e início do rateio. Salvar grava o projeto e já rateia a parcela no orçamento de cada mês até o prazo."),
                new("Dashboard", "Barras por horizonte: verde curto, amarelo médio, azul longo. Acima da meta fica vermelho, com o texto Acima da meta. Clique no card abre o detalhe."),
                new("Nome", "Nome do objetivo (ex.: viagem, reserva de emergência, carro)."),
                new("Descrição detalhada", "Texto livre do projeto (opcional). Aparece no detalhe e em preview no dashboard."),
                new("Conta do plano", "Categoria de Projetos de vida. Define o horizonte (curto/médio/longo) pelo grupo pai. Vários projetos podem usar a mesma conta."),
                new("Meta", "Valor que você quer atingir."),
                new("Prazo", "Competência alvo. Obrigatório e não pode ser antes do início do rateio."),
                new("Início do rateio", "Primeiro mês no orçamento. Padrão: mês seguinte. Faixa: mês atual até o prazo."),
                new("Parcela sugerida", "Preview só leitura: meta ÷ meses (início até o prazo, inclusive)."),
                new("Orçamento gerado", "Ao criar o projeto, o Conora grava a parcela em cada mês do intervalo. Família e vários meses leem essas linhas. Excluir sem lançamento remove as parcelas. Com lançamento, a exclusão é bloqueada."),
                new("Valor original", "Meta usada no rateio do orçamento. Não muda com os lançamentos."),
                new("Valor atualizado", "Valor original menos os lançamentos de receita na categoria do projeto."),
                new("Como aportar", "Em Lançamentos, registre uma receita na categoria do projeto. Se houver mais de um projeto na mesma conta, escolha qual. O aporte reduz o valor atualizado."),
                new("Filtro da lista", "Na própria tela: Todos, Curto, Médio e Longo. Na Home, as barras abrem o filtro correspondente."),
                new("Escopo pessoal", "Só você vê e edita."),
                new("Escopo do grupo", "Aparece para os dois; só o dono edita ou apaga. Exige grupo ativo."),
                new("Lançamento", "Receita nesta conta exige vínculo com o projeto. Se a conta tem um projeto só, o Conora preenche. Se tem mais de um, é preciso escolher antes de salvar. Aporte continua ligado ao projeto e não muda."),
                new("Pagamento", "Ao registrar um pagamento do projeto, o valor entra no orçamento do mês e também no patrimônio.")
            ]),

        new("patrimonio", "Patrimônio",
            "Bens (ativos), dívidas cadastradas (passivos) e patrimônio líquido. O tipo Ativo ou Passivo vem da categoria escolhida — o formulário não tem seletor Ativo/Passivo.",
            [
                new("Como cadastrar um bem", "Abra Cadastros → Patrimônio → Novo item. Escolha uma categoria de Ativo (ex.: Automóvel, Imóvel), informe o nome (ex.: Civic 2018) e o valor atual. Salvar grava o item. O líquido sobe."),
                new("Como cadastrar uma dívida no patrimônio", "Mesmo caminho: Novo item, categoria de Passivo (ex.: Financiamento de automóvel, Empréstimo). Nome e valor atual do que ainda deve. O líquido desce. Exemplo: carro R$ 45.000 (Ativo) e financiamento R$ 17.800 (Passivo) → líquido R$ 27.200."),
                new("Nome", "Identificação do item (bem ou dívida)."),
                new("Categoria", "Define se é Ativo ou Passivo. Escolha a conta analítica correta no plano de categorias."),
                new("Valor", "Valor atual do bem ou da dívida. Receita na categoria aumenta; despesa diminui."),
                new("Patrimônio líquido", "Ativos menos passivos. Aparece no Início e no Raio-X."),
                new("Dívida do orçamento × passivo", "Passivo é a dívida cadastrada no patrimônio. Dívida do fechamento é a conta do orçamento que ficou sem pagar no mês — veja o módulo Dívidas e Fechar mês."),
                new("Tutorial", "Na Central de ajuda há o vídeo curto Dívidas, com a Clara mostrando o caminho no app.")
            ]),

        new("dividas", "Dívidas",
            "Como o Conora trata o que ficou em aberto: no patrimônio (passivo) e, principalmente, no fechamento do mês (previsto sem lançamento marcado como dívida). O app mostra e guarda; marcar e quitar é a sua parte.",
            [
                new("Visão geral", "Há duas faces. Passivo: dívida cadastrada em Patrimônio (financiamento, empréstimo). Dívida do fechamento: ao fechar o mês, você marca as contas do orçamento que ficaram sem pagar; elas viram dívida em aberto e seguem no Raio-X. O passo a passo do fechamento está também no módulo Fechar mês."),
                new("Nada escapa, com a sua parte", "O Conora lista o em aberto e mantém a dívida marcada até você quitar. Ele não decide sozinho o que é dívida: sem a sua marca no fechamento, o valor continua sobra."),
                new("Passo a passo no fechamento", "1) Abra Fechar mês e escolha a competência. 2) Leia a prévia (resultado, orçamento, renda × despesa). 3) Em Contas em aberto, marque só o que é dívida. 4) Confira os totais Vira dívida e Continua sobra. 5) Confirme Fechar. Sem marcar, nada da lista vira dívida."),
                new("O que é conta em aberto", "Categoria com valor planejado no orçamento e sem lançamento (ou com falta). O Conora lista essas linhas para você decidir."),
                new("Marcar = dívida", "Caixa marcada: aquele valor entra como dívida nova deste fechamento e continua em aberto nos meses seguintes até quitar."),
                new("Não marcar = sobra", "Caixa sem marca: o valor continua sobra. Não vira dívida e não aparece como dívida em aberto depois."),
                new("Prévia dos totais", "Vira dívida: soma do que você marcou (só o que ainda não estava registrado). Continua sobra: o restante da lista. Dívidas em aberto: o que já vinha de meses anteriores e ainda não foi quitado."),
                new("Depois de fechar", "O atalho natural é Ver dívidas no Raio-X. Lá as categorias com dívida em aberto ficam destacadas."),
                new("Como registrar um passivo", "Cadastros → Patrimônio → Novo item → categoria Passivo → nome e valor. Detalhe no módulo Patrimônio. Passivo não substitui a dívida do fechamento: um é cadastro de patrimônio; o outro nasce do orçamento não pago."),
                new("Como quitar", "Ao lançar uma despesa no mês atual, o app pode perguntar se o valor quita dívidas. Marque as dívidas na ordem do rateio. O lançamento abate o em aberto."),
                new("Onde ver", "Fechar mês (prévia e Contas em aberto) e Raio-X (categorias com dívida em aberto)."),
                new("Família", "No grupo, o em aberto do consolidado já desconta o que a família lançou. Cada um fecha o próprio mês."),
                new("Tutorial", "Vídeo Dívidas na Central de ajuda.")
            ]),

        new("diagnostico", "Diagnóstico de renda",
            "Fontes de renda do mês e cálculo da renda gastável.",
            [
                new("Nome da fonte", "Ex.: salário, renda extra."),
                new("Competência", "Mês do diagnóstico."),
                new("Bruto", "Renda antes dos descontos."),
                new("INSS", "Desconto de INSS."),
                new("IR", "Imposto de renda retido."),
                new("Dízimo", "Informativo; no orçamento vira Contribuições/Doações, não desconto de renda."),
                new("Líquido / renda gastável", "Bruto menos INSS e IR. Base do orçamento.")
            ]),

        new("relatorios", "Relatórios",
            "Resumo do mês, exportações e links para outras funções.",
            [
                new("Resumo do mês", "Renda, despesas e resultado da competência."),
                new("Por categoria", "Quanto foi gasto em cada categoria."),
                new("Comparação", "Diferença em relação ao mês anterior."),
                new("Exportar CSV", "Baixa o movimento ou o resumo em planilha."),
                new("LGPD", "Exportar seus dados ou excluir a conta.")
            ]),

        new("importar", "Importar extrato",
            "Traz o extrato em PDF, OFX ou CSV e classifica um lançamento por vez.",
            [
                new("Arquivo", "PDF, OFX ou CSV do banco, só com dias do mês aberto."),
                new("Conta", "Confere banco e conta; cadastra se ainda não existir."),
                new("Classificar", "Sugere a categoria, confirma e grava; dá para adiar ou ignorar."),
                new("Relatório", "Mostra o que falta, o que já entrou e o que ficou para depois.")
            ]),

        new("mes", "Fechar mês",
            "Trava a competência e decide o destino do previsto sem lançamento: dívida ou sobra. Sem fechar, o histórico do mês continua aberto a alterações. Sem marcar, a dívida do orçamento não nasce.",
            [
                new("Sua parte", "O Conora mostra o que ficou em aberto e trava o mês quando você fecha. A decisão dívida ou sobra é sua: marque as caixas. Nada escapa do que você marcou; o que você não marcar não vira dívida sozinho."),
                new("Como fechar", "Abra Orçamento → Fechar mês (menu /mes). Escolha a competência. No mês atual, só a partir do dia de fechamento em Configurações → Ritmo. Revise a prévia, marque as dívidas nas Contas em aberto e confirme Fechar."),
                new("Competência", "Mês que será fechado ou reaberto."),
                new("Prévia do mês", "Antes de fechar: resultado (renda − despesa), se ficou dentro ou acima do orçamento, totais de renda e despesa, onde mais estourou e o previsto sem lançamento."),
                new("Contas em aberto (dívidas)", "Lista cada categoria com planejado e sem lançamento. Marque a caixa do que é dívida. O Conora mostra três totais: Vira dívida (marcado), Continua sobra (não marcado) e Dívidas em aberto (meses anteriores ainda não quitados). Em grupo, o em aberto já desconta o que a família lançou."),
                new("Marcar dívida no fechamento", "Só o que você marcar vira dívida nova deste mês. O que ficar sem marca continua sobra e some dessa lista no próximo ciclo. Já registrado como dívida aparece marcado e bloqueado."),
                new("O que acontece ao confirmar", "O mês trava: não entram lançamentos novos naquela competência. As dívidas marcadas ficam em aberto. A tela sugere Ver dívidas no Raio-X quando houver dívida nova ou em aberto."),
                new("Fechar", "Pede confirmação. Depois do sim, lança o fechamento e as dívidas marcadas. Não dá para desfazer sem Reabrir."),
                new("Mês fechado", "Por ora não há lançamento retroativo; reabra o mês se precisar corrigir."),
                new("Reabrir", "Exige motivo escrito; só quem fechou (dono) reabre. Ao reabrir, o mês volta a aceitar lançamentos."),
                new("No grupo", "Cada pessoa fecha o próprio mês; a visão somada avisa se um ainda está aberto."),
                new("Dia de fechamento", "Em Ritmo, o dia da competência em que o mês atual passa a poder fechar. Antes desse dia, o fechamento do mês corrente fica bloqueado."),
                new("Por voz", "Com a voz ligada, diga ao Ian ou à Clara “feche o mês” e confirme com um sim. Eles abrem o fluxo; a marcação das dívidas nas Contas em aberto continua na tela — essa escolha é sua. “Feche o Conora” encerra o aplicativo — não fecha o mês.")
            ]),

        new("plano", "Plano e assinatura",
            "Situação da assinatura do workspace.",
            [
                new("Plano", "Mensal ou anual."),
                new("Status", "Ativo, expirado ou somente leitura."),
                new("Validade", "Até quando o plano permite gravar.")
            ]),

        new("whatsapp", "WhatsApp",
            "Lançamentos por mensagem, depois de vincular o número em Configurações. Só a conversa que você inicia: o Conora não manda aviso proativo pelo WhatsApp. O link conora.com.br/app abre o aplicativo se ele estiver instalado neste celular.",
            [
                new("Como conectar", "Abra Configurações → WhatsApp → Abrir WhatsApp. A mensagem já abre pronta, com um código desta conta. Envie no aparelho. Quando o Conora receber, o número fica vinculado. Use Trocar número se precisar de outro celular."),
                new("Vínculo", "Um número por conta. O vínculo é desta conta Conora; no grupo familiar cada um conecta o próprio WhatsApp."),
                new("Como lançar por mensagem", "Com o número vinculado, escreva o lançamento na conversa (valor, descrição, conta). A mensagem vira rascunho. O lançamento só entra quando você confirma."),
                new("Confirmação", "Revise o rascunho no app ou no fluxo de confirmação. Sem confirmação, nada é gravado."),
                new("Avisos", "Mensagens proativas (mês com pendência, conta vencendo) vão por notificação push e pelos canais já existentes no app — não pelo WhatsApp."),
                new("Desvincular", "Em Configurações → WhatsApp, desvincule o número. Confirme; o código antigo deixa de valer."),
                new("Abrir o aplicativo", "O endereço conora.com.br/app abre o Conora instalado. Validar e-mail e redefinir senha continuam abrindo o aplicativo do mesmo jeito."),
                new("Tutorial", "Vídeo WhatsApp na Central de ajuda, com o Ian mostrando a conexão.")
            ]),

        new("menu", "Menu e preferências",
            "Navegação e aparência do aplicativo.",
            [
                new("Menu principal", "Início, Lançamentos, Raio-X, Orçamento e Relatórios."),
                new("Cadastros", "Guia recolhida no menu: Contas, Cartões, Categorias, Projetos, Patrimônio e Membros."),
                new("Configurações", "Item no rodapé do menu lateral (ícone de engrenagem). Preferências de ritmo, e-mails, reserva e retrospectiva."),
                new("Menu da conta", "Avatar no topo: Perfil, Temas, Plano, Central de ajuda e Sair. Temas abre o submenu com todos os temas do app."),
                new("Recolher menu", "No desktop largo, deixa só os ícones para ganhar espaço."),
                new("Tema", "No menu da conta → Temas: escolha Claro, Noite, Contraste e demais opções. Fica neste aparelho."),
                new("Marca Conora", "Logo e wordmark Conora na tela de login, splash e ícones do PWA/app. Onra aparece só como assinatura da empresa."),
                new("Salvar", "Ao gravar um cadastro ou lançamento, um aviso confirma que salvou. Cancelar descarta o rascunho."),
                new("Versão", "Número do app no rodapé do menu (ex.: 0.1.2).")
            ]),

        new("configuracoes", "Configurações",
            "Preferências de cada usuário. Abra pelo item Configurações no rodapé do menu lateral.",
            [
                new("Ritmo", "Sessão com modo discreto, comunicação, reserva, dia de fechamento, alerta do orçamento, evolução das fotos do Ian e da Clara, jornada na tela inicial e voz."),
                new("Modo discreto", "Desligado: mostra jornada e celebrações. Ligado: só números, sem celebrações."),
                new("Autorizar recebimento de e-mails", "Na caixa Comunicação, em Ritmo. Ligado por padrão. Ligado: o sistema envia avisos e convites para o seu e-mail. Desligar grava opt-out. Religar remove só o opt-out seu — não apaga bloqueios por bounce ou reclamação do provedor."),
                new("Autorizar WhatsApp", "Na caixa Comunicação: permite avisos e convites no número vinculado. Separado do vínculo do WhatsApp (sessão WhatsApp nesta mesma tela)."),
                new("O que os e-mails cobrem", "Convites de grupo, avisos de vínculo aceito e outras mensagens transacionais do Conora. Layout com identidade visual do produto."),
                new("Meta da reserva (meses)", "Quantos meses de despesas essenciais você mira na reserva (1 a 24; padrão 6)."),
                new("Dia de fechamento do mês", "Dia da competência (1 a 31) em que você costuma fechar o mês. Separado do dia de fechamento do cartão."),
                new("Alerta de atenção do orçamento", "Percentual em que a conta do orçamento entra em atenção (amarelo). Em 100% é limite; acima é estourou."),
                new("Evolução das fotos do Ian e da Clara", "Ligado: foto e voz seguem os marcos. Desligado: ficam nos 30 anos."),
                new("Voz no Conora", "Caixa em Ritmo. Desligada por padrão. Ligada: arco de voz no Início e conversa com o Ian ou a Clara. Desligada: sem microfone; o retrato continua."),
                new("Confirmar lançamento por voz", "Só aparece com a voz ligada. Ligado: o personagem pede um sim antes de gravar o lançamento falado. Desligado: grava direto depois de entender o pedido."),
                new("Jornada na tela inicial", "Mostrar ou fechar a Jornada Raio X no Início. Fechar tira de todos os aparelhos da conta."),
                new("Retrospectiva", "Incluir ou não valores absolutos (além de percentuais e marcos) na retrospectiva."),
                new("WhatsApp", "Sessão própria nesta tela: conectar ou desvincular o número para lançar por mensagem."),
                new("Salvar / Cancelar", "Só grava ao tocar Salvar. Cancelar descarta o rascunho e volta ao último estado salvo."),
                new("Conta", "Atalhos para Plano e Perfil; exportar dados (LGPD) ou excluir a conta."),
                new("Nome de exibição", "Como você aparece no grupo e nos avisos — edite em Perfil."),
                new("Tema", "Troque pelo menu da conta → Temas (fica neste aparelho).")
            ]),

        new("ian", "Ian e Clara (voz)",
            "Companheiros de voz. Ligam e desligam em Configurações → Ritmo. Só falam da sua conta Conora e usam esta Central de ajuda para explicar o caminho nas telas.",
            [
                new("Como ligar", "Configurações → Ritmo → ligue a voz. Salve. No Início aparece o arco de voz."),
                new("Como chamar", "Escolha Ian ou Clara no Início. Fale o nome ou toque no rosto. Depois diga o pedido. Sem o nome (e sem toque), a fala da sala não vira comando."),
                new("O que pedir", "Abrir uma tela, lançar, registrar orçamento, perguntar saldo/renda/despesa/previsto, perguntar como fazer algo no app, fechar o mês (com sim), repetir ou desfazer o último lançamento por voz (com sim), convidar o cônjuge pelo e-mail (com sim), fechar o Conora."),
                new("Só a sua conta", "Números e lançamentos saem só desta conta. No grupo, a visão Família que você já vê na tela. Eles não perguntam sobre outra pessoa nem sobre assunto que o Conora não guarda."),
                new("Sua parte", "Eles ajudam a fazer e a lembrar o caminho. Cadastrar, lançar, marcar dívida no fechamento e confirmar o sim continuam sendo seus."),
                new("Como fazer", "A resposta de “como faço” sai dos módulos desta Central de ajuda. Quando couber, eles abrem a tela."),
                new("Desligar", "Configurações → Ritmo → desligue a voz. O microfone some. O retrato e a evolução das fotos continuam nas caixas próprias.")
            ]),

        new("familia-primeiro", "Família-primeiro (visão consolidada)",
            "Como o Conora trata o plano de contas e as telas analíticas depois do modelo Família-primeiro.",
            [
                new("Ideia", "O casal (ou a família) vê o mesmo plano de categorias. A visão Pessoal/Família soma valores, não esconde linhas do plano."),
                new("Categorias", "O plano é o mesmo para o grupo. Quem entra traz só o que for novo para o responsável analisar. Aceitar copia para todos; recusar remove dos dois."),
                new("Orçamento e Raio-X", "Com grupo, o seletor Visão padrão é Família (consolidado). Pessoal mostra só o privado. Sem categorias na visão, a tela mostra estado vazio — não fica em \"Carregando…\"."),
                new("Sozinho", "Sem grupo ativo, você usa o próprio plano (categorias Família por padrão) e edita o orçamento sem precisar de responsável."),
                new("Em grupo", "Só o responsável pelo orçamento edita o planejado consolidado. O outro membro vê a visão Família em leitura para o planejado."),
                new("Projetos", "Continua à parte: ao criar o projeto, escolha Pessoal ou Família (grupo). Não é o mesmo campo do escopo da categoria."),
                new("Isolamento", "Mesmo na visão Família, ninguém edita lançamento, conta bancária ou cartão do outro. A soma é de leitura e de planejado compartilhado, não de caixa único.")
            ])
    ];

    public HelpResponse Get() => new(Steps, Glossary, Modules);

    public HelpStepResponse? GetStep(string key)
        => Steps.FirstOrDefault(s => s.Key.Equals(key, StringComparison.OrdinalIgnoreCase));

    public HelpModuleResponse? GetModule(string key)
        => Modules.FirstOrDefault(m => m.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
}
