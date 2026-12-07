namespace Conora.Services.Contracts;

public sealed record CloseMonthRequest(IReadOnlyList<Guid>? CategoryIds = null);

public sealed record MonthClosePreviewSummaryResponse(string CompetenceYm, string Summary);

public sealed record CloseGapResponse(
    Guid CategoryId,
    string CategoryName,
    decimal PlannedAmount,
    decimal ActualAmount,
    decimal OpenAmount,
    bool AlreadyRegistered);

public sealed record PendingDebtPaymentResponse(
    DateTime PaidOn,
    decimal Amount);

public sealed record PendingDebtResponse(
    Guid Id,
    string CompetenceYm,
    Guid CategoryId,
    string CategoryName,
    decimal OriginalAmount,
    decimal OpenAmount,
    DateTime? PaidAt,
    IReadOnlyList<PendingDebtPaymentResponse> Payments);
