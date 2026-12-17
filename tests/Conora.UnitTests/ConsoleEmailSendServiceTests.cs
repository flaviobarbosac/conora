using Conora.Infrastructure.Email;
using Conora.Services;
using Xunit;

namespace Conora.UnitTests;

public class ConsoleEmailSendServiceTests
{
    [Theory]
    [InlineData("boas-vindas", true)]
    [InlineData("uso-3", true)]
    [InlineData("hotmart", true)]
    [InlineData("personalizado", true)]
    [InlineData("validar-email", false)]
    [InlineData("redefinir-senha", false)]
    [InlineData("convite-grupo", false)]
    [InlineData("exclusao", false)]
    [InlineData("marco", false)]
    public void Only_safe_catalog_keys_can_be_sent(string key, bool allowed)
        => Assert.Equal(allowed, ConsoleEmailSendService.IsAllowed(key));

    [Fact]
    public void Custom_email_starts_with_hello_and_keeps_the_message()
    {
        var email = ConsoleEmailSendService.BuildCustom("Maria", "Assunto de teste", "Seu orçamento está pronto.");

        Assert.Equal("personalizado", email.Key);
        Assert.Equal("Assunto de teste", email.Subject);
        Assert.Equal("Assunto de teste", email.Content.Title);
        Assert.Equal("Vivendo bem o presente, planejando um futuro melhor.", email.Content.Subtitle);
        Assert.Equal(2, email.Content.Paragraphs.Count);
        Assert.Equal("Olá Maria,", email.Content.Paragraphs[0]);
        Assert.Equal("Seu orçamento está pronto.", email.Content.Paragraphs[1]);
    }

    [Fact]
    public void Custom_email_keeps_line_breaks_in_html()
    {
        var message = "Primeira linha.\n\nSegunda linha.";
        var email = ConsoleEmailSendService.BuildCustom("Maria", "Assunto", message);
        var html = new EmailLayoutRenderer("https://conora.com.br/app/brand", "Conora", "https://conora.com.br/app/ajuda")
            .RenderHtml(email.Content);

        Assert.Equal(message, email.Content.Paragraphs[1]);
        Assert.Contains("Primeira linha.<br><br>Segunda linha.", html);
    }
}
