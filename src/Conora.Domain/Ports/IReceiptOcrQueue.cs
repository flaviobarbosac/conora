namespace Conora.Domain.Ports;

public interface IReceiptOcrQueue
{
    /// <summary>Readings still open that were created before <paramref name="createdBefore"/>.</summary>
    Task<IReadOnlyList<(Guid Id, Guid UsuarioId)>> ListProcessingAsync(
        int take,
        DateTime createdBefore,
        CancellationToken ct = default);

    Task<IReadOnlyList<(Guid Id, Guid UsuarioId, string ImageObjectKey)>> ListExpiredImagesAsync(
        int take,
        CancellationToken ct = default);
}
