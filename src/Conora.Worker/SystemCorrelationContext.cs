using Conora.Domain.Ports;

namespace Conora.Worker;

/// <summary>Worker has no HTTP request — fills correlation for services that require it.</summary>
public sealed class SystemCorrelationContext : ICorrelationContext
{
    public string CorrelationId { get; } = Guid.NewGuid().ToString("N");
    public string Actor => "worker";
    public string? ClientIp => null;
    public bool FromNativeApp => false;
}
