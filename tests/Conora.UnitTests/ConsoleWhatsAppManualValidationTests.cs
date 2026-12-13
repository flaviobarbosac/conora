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

    private static AppDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new AppDbContext(options);
    }

    private sealed class StubMessenger : IWhatsAppMessenger
    {
        public bool IsConfigured => true;

        public Task<WhatsAppSendResult> SendTextAsync(string phoneE164, string text, CancellationToken ct)
            => Task.FromResult(new WhatsAppSendResult(true, null));

        public Task<WhatsAppSendResult> SendTemplateAsync(
            string phoneE164,
            string templateName,
            IReadOnlyList<string> bodyParameters,
            string? buttonUrlSuffix,
            CancellationToken ct)
            => Task.FromResult(new WhatsAppSendResult(true, null));

        public Task<(byte[] Bytes, string MimeType)?> DownloadMediaAsync(string mediaId, CancellationToken ct)
            => Task.FromResult<(byte[] Bytes, string MimeType)?>(null);
    }
}
