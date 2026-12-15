using Fdw.Documents.Records.Abstractions.Links;
using Fdw.Results;

namespace Fdw.Documents.Records.Tests.Scenarios;

/// <summary>A second source that claims a kind (FDW-8979): it says every target is there.</summary>
internal sealed class FakeLinkTargetSource(params string[] kinds) : ILinkTargetSource
{
    /// <inheritdoc />
    public IReadOnlyList<string> Kinds { get; } = kinds;

    /// <inheritdoc />
    public Task<IGenericResult<bool>> Exists(Guid tenantId, Guid organizationId, string targetKind, Guid targetId, CancellationToken cancellationToken = default) =>
        Task.FromResult(GenericResult<bool>.Success(true));
}
