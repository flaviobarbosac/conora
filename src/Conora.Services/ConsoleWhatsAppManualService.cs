using Conora.Domain.Entities;
using Conora.Domain.Exceptions;
using Conora.Domain.Ports;
using Conora.Infrastructure.Persistence;
using Conora.Services.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Conora.Services;

/// <summary>Immediate WhatsApp send for console operators: approved live templates or free text inside the 24h window.</summary>
public sealed class ConsoleWhatsAppManualService
{
    private readonly AppDbContext _db;
    private readonly IWhatsAppMessenger _whatsApp;
    private readonly WhatsAppLiveBroadcastService _live;
    private readonly WhatsAppInboundWindowService _windows;

    public ConsoleWhatsAppManualService(
        AppDbContext db,
        IWhatsAppMessenger whatsApp,
        WhatsAppLiveBroadcastService live,
        WhatsAppInboundWindowService windows)
    {
        _db = db;
        _whatsApp = whatsApp;
        _live = live;
        _windows = windows;
    }

    public async Task<WhatsAppWindowResponse> WindowAsync(Guid usuarioId, CancellationToken ct)
        => new(await _windows.IsOpenAsync(usuarioId, ct));

    public async Task<ConsoleSendResult> SendAsync(ConsoleWhatsAppManualRequest request, CancellationToken ct)
    {
        var template = (request.Template ?? "").Trim().ToLowerInvariant();
        var ids = (request.UserIds ?? []).Where(id => id != Guid.Empty).Distinct().ToList();
        if (ids.Count == 0)
            throw new ValidationException("userIds", "Escolha ao menos uma pessoa.");

        if (template == "livre")
            return await SendFreeAsync(ids, request.Message, ct);

        if (template is not ("convite" or "confirmacao" or "lembrete" or "agora" or "boasvindas"))
            throw new ValidationException("template", "Modelo inválido.");

        var result = await _live.SendToAccountPhoneAsync(
            new LiveBroadcastRequest(
                template,
                ids,
                request.EventName ?? "",
                request.Date,
                request.Time,
                request.UrlSuffix ?? ""),
            ct);

        return new ConsoleSendResult(result.Targeted, result.Sent, result.Skipped, result.Failed, result.Detail);
    }

    private async Task<ConsoleSendResult> SendFreeAsync(IReadOnlyList<Guid> ids, string? message, CancellationToken ct)
    {
        if (ids.Count != 1)
            throw new ValidationException("userIds", "A mensagem livre só pode ir para uma pessoa.");

        var text = (message ?? "").Trim();
        if (text.Length == 0)
            throw new ValidationException("message", "Informe a mensagem.");
        if (text.Length > 4000)
            text = text[..4000];

        var userId = ids[0];
        if (!await _windows.IsOpenAsync(userId, ct))
            throw new ValidationException("template", "Esta pessoa não escreveu para o Conora nas últimas 24 horas.");

        if (!_whatsApp.IsConfigured)
            throw new ValidationException("whatsapp", "WhatsApp não configurado.");

        var user = await _db.Users.IgnoreQueryFilters().AsNoTracking()
            .Where(item => item.DeletedAt == null && item.Id == userId)
            .Select(item => new { item.Id, item.WhatsAppNoticesEnabled })
            .FirstOrDefaultAsync(ct);
        if (user is null)
            return new ConsoleSendResult(1, 0, 1, 0, "Pessoa não encontrada.");

        if (!user.WhatsAppNoticesEnabled)
            return new ConsoleSendResult(1, 0, 1, 0, "A pessoa não autorizou avisos no WhatsApp.");

        var phone = await _db.WhatsAppLinks.IgnoreQueryFilters().AsNoTracking()
            .Where(link => link.DeletedAt == null && link.UsuarioId == userId && link.PhoneE164 != "")
            .Select(link => link.PhoneE164)
            .FirstOrDefaultAsync(ct);
        if (string.IsNullOrWhiteSpace(phone))
            return new ConsoleSendResult(1, 0, 1, 0, "A pessoa não tem WhatsApp vinculado.");

        var result = await _whatsApp.SendTextAsync(phone, text, ct);
        if (!result.Sent)
            return new ConsoleSendResult(1, 0, 0, 1, result.Error ?? "O WhatsApp não aceitou a mensagem.");

        var detail = string.IsNullOrWhiteSpace(result.MessageId)
            ? "A Meta aceitou o envio, sem identificador."
            : "Identificador: " + result.MessageId;
        return new ConsoleSendResult(1, 1, 0, 0, detail);
    }
}
