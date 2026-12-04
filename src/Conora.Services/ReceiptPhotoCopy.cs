namespace Conora.Services;

public static class ReceiptPhotoCopy
{
    public const string ManualQuestion =
        "Não consegui ler tudo nesta foto. Quer preencher o que faltou?";

    public const string ClearerPhoto =
        "Sem problema. Manda uma foto mais nítida, com o nome de quem recebeu, a data e o valor bem visíveis. Aí eu lanço pra você.";

    public const string ReaderUnavailable =
        "A leitura automática está fora do ar neste momento. Sua foto está boa: tente de novo em alguns minutos ou lance manualmente.";

    public const string SendAgain =
        "Não consegui concluir a leitura desta foto. Envie de novo, por favor.";

    public const string UnsupportedFile =
        "Não consegui abrir este arquivo. Envie uma foto (JPEG, PNG, WebP ou HEIC) ou um PDF.";
}
