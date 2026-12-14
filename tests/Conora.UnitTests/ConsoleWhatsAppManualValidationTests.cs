using Conora.Domain.Entities;
using Conora.Domain.Exceptions;
using Conora.Domain.Ports;
using Conora.Infrastructure.Persistence;
using Conora.Services;
using Conora.Services.Contracts;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Conora.UnitTests;

public class ConsoleWhatsAppManualValidationTests
{
    [Fact]
    public async Task Free_text_rejects_more_than_one_person()
    {
        await using var db = CreateDb();
        var service = new ConsoleWhatsAppManualService(
            db,
            new StubMessenger(),
            new WhatsAppLiveBroadcastService(db, new StubMessenger()),
            new WhatsAppInboundWindowService(db));

        var error = await Assert.ThrowsAsync<ValidationException>(() =>
            service.SendAsync(
                new ConsoleWhatsAppManualRequest(
                    "livre",
                    [Guid.CreateVersion7(), Guid.CreateVersion7()],
                    Message: "oi"),
                CancellationToken.None));

        Assert.Contains("userIds", error.Errors.Keys);
    }

    [Fact]
    public async Task Free_text_rejects_closed_window()
    {
        await using var db = CreateDb();
        var userId = Guid.CreateVersion7();
        var service = new ConsoleWhatsAppManualService(
            db,
            new StubMessenger(),
            new WhatsAppLiveBroadcastService(db, new StubMessenger()),
            new WhatsAppInboundWindowService(db));

        var error = await Assert.ThrowsAsync<ValidationException>(() =>
            service.SendAsync(
                new ConsoleWhatsAppManualRequest("livre", [userId], Message: "oi"),
                CancellationToken.None));

        Assert.Contains("template", error.Errors.Keys);
    }

    [Fact]
    public async Task Unknown_template_is_rejected()
    {
        await using var db = CreateDb();
        var service = new ConsoleWhatsAppManualService(
            db,
            new StubMessenger(),
            new WhatsAppLiveBroadcastService(db, new StubMessenger()),
            new WhatsAppInboundWindowService(db));

        var error = await Assert.ThrowsAsync<ValidationException>(() =>
            service.SendAsync(
                new ConsoleWhatsAppManualRequest("xyz", [Guid.CreateVersion7()]),
                CancellationToken.None));

        Assert.Contains("template", error.Errors.Keys);
    }

    [Fact]
    public async Task Manual_template_uses_the_account_phone_without_a_link()
    {
        var user = User.Create("Maria Silva", "maria-conta@example.com");
        user.UpdateContact("27999887766", "29010000", "Rua A", "10", "Centro", "Vitória", "ES");
        await using var db = CreateDb(user.Id);
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var messenger = new StubMessenger();
        var service = new ConsoleWhatsAppManualService(
            db,
            messenger,
            new WhatsAppLiveBroadcastService(db, messenger),
            new WhatsAppInboundWindowService(db));

        var result = await service.SendAsync(
            new ConsoleWhatsAppManualRequest(
                "convite",
                [user.Id],
                "Organização da vida financeira",
                "05/12/2026",
                "19h",
                "https://conora.com.br/live/organizacao-financeira"),
            CancellationToken.None);

        Assert.Equal(1, result.Sent);
        Assert.Equal(0, result.Skipped);
        Assert.Equal("conora_live", messenger.Template);
        Assert.Equal("5527999887766", messenger.Phone);
    }

    [Theory]
    [InlineData("convite", "conora_live")]
    [InlineData("confirmacao", "conora_live_confirmacao")]
    [InlineData("lembrete", "conora_live_lembrete")]
    [InlineData("agora", "conora_live_agora")]
    public async Task Live_template_adds_country_code_and_does_not_need_the_24h_window(string template, string metaName)
    {
        var user = User.Create("Flavio Barbosa", $"{template}@example.com");
        user.UpdateContact("27 99296-9013", "29010000", "Rua A", "10", "Centro", "Vitória", "ES");
        await using var db = CreateDb(user.Id);
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var messenger = new StubMessenger();
        var service = new ConsoleWhatsAppManualService(
            db,
            messenger,
            new WhatsAppLiveBroadcastService(db, messenger),
            new WhatsAppInboundWindowService(db));

        var result = await service.SendAsync(
            new ConsoleWhatsAppManualRequest(
                template,
                [user.Id],
                "Live de teste",
                template is "lembrete" or "agora" ? null : "14/12/2026",
                template == "agora" ? null : "19h",
                "https://conora.com.br/live/teste"),
            CancellationToken.None);

        Assert.Equal(1, result.Sent);
        Assert.Equal(0, result.Failed);
        Assert.Equal(metaName, messenger.Template);
        Assert.Equal("5527992969013", messenger.Phone);
        Assert.Equal(template switch
        {
            "lembrete" => 3,
            "agora" => 2,
            _ => 4
        }, messenger.Body!.Count);
    }

    [Fact]
    public async Task Account_phone_without_area_code_is_not_sent()
    {
        var user = User.Create("Flavio Barbosa", "curto@example.com");
        user.UpdateContact("999", "29010000", "Rua A", "10", "Centro", "Vitória", "ES");
        await using var db = CreateDb(user.Id);
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var messenger = new StubMessenger();
        var service = new ConsoleWhatsAppManualService(
            db,
            messenger,
            new WhatsAppLiveBroadcastService(db, messenger),
            new WhatsAppInboundWindowService(db));

        var result = await service.SendAsync(
            new ConsoleWhatsAppManualRequest(
                "lembrete",
                [user.Id],
                "Live de teste",
                null,
                "19h",
                "https://conora.com.br/live/teste"),
            CancellationToken.None);

        Assert.Equal(0, result.Sent);
        Assert.Equal(1, result.Skipped);
        Assert.Null(messenger.Template);
        Assert.Contains("55", result.Detail);
    }

    [Theory]
    [InlineData("convite")]
    [InlineData("confirmacao")]
    [InlineData("lembrete")]
    [InlineData("agora")]
    public async Task Live_template_blocks_a_number_that_cannot_take_the_country_code(string template)
    {
        var user = User.Create("Flavio Barbosa", $"{template}-invalido@example.com");
        user.UpdateContact("279999296013", "29010000", "Rua A", "10", "Centro", "Vitória", "ES");
        await using var db = CreateDb(user.Id);
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var messenger = new StubMessenger();
        var service = new ConsoleWhatsAppManualService(
            db,
            messenger,
            new WhatsAppLiveBroadcastService(db, messenger),
            new WhatsAppInboundWindowService(db));

        var result = await service.SendAsync(
            new ConsoleWhatsAppManualRequest(
                template,
                [user.Id],
                "Live de teste",
                template is "lembrete" or "agora" ? null : "14/12/2026",
                template == "agora" ? null : "19h",
                "https://conora.com.br/live/teste"),
            CancellationToken.None);

        Assert.Equal(0, result.Sent);
        Assert.Null(messenger.Template);
        Assert.Contains("55", result.Detail);
    }

    [Fact]
    public async Task Lembrete_sends_its_own_template()
    {
        var user = User.Create("Maria Silva", "maria-lembrete@example.com");
        await using var db = CreateDb(user.Id);
        var link = WhatsAppLink.Create("55279998843408");
        link.UsuarioId = user.Id;
        db.Users.Add(user);
        db.WhatsAppLinks.Add(link);
        await db.SaveChangesAsync();

        var messenger = new StubMessenger();
        var service = new WhatsAppLiveBroadcastService(db, messenger);
        var result = await service.SendAsync(
            new LiveBroadcastRequest(
                "lembrete",
                [user.Id],
                "Organização da vida financeira",
                null,
                "19h",
                "https://conora.com.br/live/organizacao-financeira"),
            CancellationToken.None);

        Assert.Equal(1, result.Sent);
        Assert.Equal("conora_live_lembrete", messenger.Template);
        Assert.Equal(["Maria", "Organização da vida financeira", "19h"], messenger.Body);
        Assert.Equal("live/organizacao-financeira", messenger.Button);
    }

    [Fact]
    public async Task Convite_sends_approved_template_with_path_only()
    {
        var user = User.Create("Maria Silva", "maria-live@example.com");
        await using var db = CreateDb(user.Id);
        var link = WhatsAppLink.Create("55279998843407");
        link.UsuarioId = user.Id;
        db.Users.Add(user);
        db.WhatsAppLinks.Add(link);
        await db.SaveChangesAsync();

        var messenger = new StubMessenger();
        var service = new WhatsAppLiveBroadcastService(db, messenger);
        var result = await service.SendAsync(
            new LiveBroadcastRequest(
                "convite",
                [user.Id],
                "Organização da vida financeira",
                "05/12/2026",
                "19h",
                "https://conora.com.br/live/organizacao-financeira"),
            CancellationToken.None);

        Assert.Equal(1, result.Sent);
        Assert.Equal("conora_live", messenger.Template);
        Assert.Equal(
            ["Maria", "Organização da vida financeira", "05/12/2026", "19h"],
            messenger.Body);
        Assert.Equal("live/organizacao-financeira", messenger.Button);
    }

    [Fact]
    public async Task Welcome_sends_the_utility_template_with_the_first_name_only()
    {
        var user = User.Create("Flavio Barbosa", "flavio-boasvindas@example.com");
        user.UpdateContact("27 99296-9013", "29010000", "Rua A", "10", "Centro", "Vitória", "ES");
        await using var db = CreateDb(user.Id);
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var messenger = new StubMessenger();
        var service = new ConsoleWhatsAppManualService(
            db,
            messenger,
            new WhatsAppLiveBroadcastService(db, messenger),
            new WhatsAppInboundWindowService(db));

        var result = await service.SendAsync(
            new ConsoleWhatsAppManualRequest("boasvindas", [user.Id]),
            CancellationToken.None);

        Assert.Equal(1, result.Sent);
        Assert.Equal("conora_boas_vindas", messenger.Template);
        Assert.Equal(["Flavio"], messenger.Body);
        Assert.Equal("5527992969013", messenger.Phone);
        Assert.Null(messenger.Button);
    }

    private static AppDbContext CreateDb(Guid? tenantId = null)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        ITenantContext? tenant = tenantId is Guid id ? new FakeTenant(id) : null;
        return new AppDbContext(options, tenant);
    }

    private sealed class FakeTenant(Guid id) : ITenantContext
    {
        public Guid? UsuarioId => id;
        public bool IsAuthenticated => true;
        public void Set(Guid usuarioId) { }
        public void AdoptClient(Guid clientUsuarioId) { }
    }

    private sealed class StubMessenger : IWhatsAppMessenger
    {
        public string? Phone { get; private set; }
        public string? Template { get; private set; }
        public IReadOnlyList<string>? Body { get; private set; }
        public string? Button { get; private set; }
        public bool IsConfigured => true;

        public Task<WhatsAppSendResult> SendTextAsync(string phoneE164, string text, CancellationToken ct)
            => Task.FromResult(new WhatsAppSendResult(true, null));

        public Task<WhatsAppSendResult> SendTemplateAsync(
            string phoneE164,
            string templateName,
            IReadOnlyList<string> bodyParameters,
            string? buttonUrlSuffix,
            CancellationToken ct)
        {
            Phone = phoneE164;
            Template = templateName;
            Body = bodyParameters;
            Button = buttonUrlSuffix;
            return Task.FromResult(new WhatsAppSendResult(true, null));
        }

        public Task<(byte[] Bytes, string MimeType)?> DownloadMediaAsync(string mediaId, CancellationToken ct)
            => Task.FromResult<(byte[] Bytes, string MimeType)?>(null);
    }
}
