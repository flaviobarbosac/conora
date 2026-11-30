using Conora.Domain.Enums;

namespace Conora.Services.Contracts;

public sealed record PatrimonyItemRequest(Guid CategoryId, string Name, decimal Amount);

public sealed record UpdatePatrimonyItemRequest(Guid CategoryId, string Name, decimal Amount);

public sealed record PatrimonyItemResponse(
    Guid Id,
    Guid CategoryId,
    string CategoryName,
    string Name,
    CategorySection Section,
    string GroupName,
    decimal Amount,
    string? CategoryCode = null,
    Guid? LifeProjectId = null,
    string? LifeProjectName = null);

public sealed record PatrimonyGroupTotal(string GroupName, CategorySection Section, decimal Amount);

public sealed record PatrimonySummaryResponse(
    decimal AccountsBalance,
    decimal AssetsTotal,
    decimal AssetsInUse,
    decimal AssetsNotInUse,
    decimal UnpaidCardInvoices,
    decimal LiabilitiesTotal,
    decimal NetWorth,
    IReadOnlyList<PatrimonyGroupTotal> Groups,
    IReadOnlyList<PatrimonyItemResponse> Items);

/// <summary>Reserve base = average monthly essential spending. Source: Last3Months | AvailableMonths | Budget | None.</summary>
public sealed record ReserveResponse(
    string ReferenceYm,
    decimal MonthlyEssentialAverage,
    int MonthsConsidered,
    string Source,
    decimal ReserveBalance = 0,
    decimal MonthsCovered = 0,
    int TargetMonths = 6,
    decimal ProgressPercent = 0);
