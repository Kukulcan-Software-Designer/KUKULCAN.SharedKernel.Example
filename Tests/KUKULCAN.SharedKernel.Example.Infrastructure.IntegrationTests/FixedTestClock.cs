using KUKULCAN.SharedKernel.Abstractions;

namespace KUKULCAN.SharedKernel.Example.Infrastructure.IntegrationTests;

/// <summary>
/// Provides a deterministic UTC clock for integration tests that exercise date-sensitive behavior.
/// </summary>
internal sealed class FixedTestClock(DateTimeOffset utcNow) : IClock
{
    public DateTimeOffset UtcNow { get; } = utcNow.ToUniversalTime();
}
