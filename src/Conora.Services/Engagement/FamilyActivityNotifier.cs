using Conora.Domain.Enums;
using Conora.Domain.Ports;
using Conora.Repository.Interface;
using Microsoft.Extensions.Logging;

namespace Conora.Services.Engagement;

/// <summary>Push to other family members for shared activity (through the gate).</summary>
public sealed class FamilyActivityNotifier
{
    private readonly FamilyGroupService _family;
    private readonly ITenantContext _tenant;
    private readonly IUserRepository _users;
    private readonly EngagementPeerDispatch _peers;
    private readonly ILogger<FamilyActivityNotifier> _logger;

    public FamilyActivityNotifier(
        FamilyGroupService family,
        ITenantContext tenant,
        IUserRepository users,
        EngagementPeerDispatch peers,
        ILogger<FamilyActivityNotifier> logger)
    {
        _family = family;
        _tenant = tenant;
        _users = users;
        _peers = peers;
        _logger = logger;
    }

    public Task NotifyExpenseAsync(CancellationToken ct)
        => NotifyAsync(
            "Família",
            name => $"{name} lançou um gasto. Quer conferir?",
            "family_expense",
            "/lancamentos/extrato",
            ct);

    public Task NotifyGoalReachedAsync(string projectName, CancellationToken ct)
    {
        var project = string.IsNullOrWhiteSpace(projectName) ? "um projeto" : projectName.Trim();
        return NotifyAsync(
            "Meta alcançada",
            name => $"{name} fechou a meta de {project}. Quer ver?",
            "family_goal",
            "/projetos",
            ct);
    }

    private async Task NotifyAsync(
        string title,
        Func<string, string> bodyFor,
        string variantKey,
        string route,
        CancellationToken ct)
    {
        if (_tenant.UsuarioId is not Guid actorId)
            return;

        try
        {
            var members = await _family.GetReadableUsuarioIdsAsync(ct, SharingScope.Family);
            var others = members.Where(id => id != actorId).Distinct().ToList();
            if (others.Count == 0)
                return;

            var actor = await _users.FindActiveByIdAsync(actorId, ct);
            var name = EngagementCopy.FirstName(actor?.Name);
            var body = bodyFor(name);
            var data = new Dictionary<string, string> { ["route"] = route };

            // Plan: at most one family push per day per recipient (gate Kind-dedupes).
            foreach (var recipientId in others)
            {
                await _peers.TrySendAsAsync(
                    recipientId,
                    new EngagementSendRequest(
                        EngagementKind.FamilyActivity,
                        title,
                        body,
                        variantKey,
                        data),
                    ct);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Family activity push failed ({Variant})", variantKey);
        }
    }
}
