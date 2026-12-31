using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Documents.Records.Abstractions.Links;
using Fdw.Documents.Records.Abstractions.Results;
using Fdw.Documents.Records.Logging;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Documents.Records;

/// <summary>
/// Answers for every kind the owning packages declare in <see cref="DocumentLinkTargetKinds"/> (FDW-8979), by asking <see cref="ICitedConfigurations"/> where the target
/// stands in the domain that owns it: the one check FDW already makes for a member another domain holds (a tag link, an evaluation link).
/// </summary>
/// <remarks>
/// A target is there when it is current and its own row states the organization's tenant (<see cref="ICitedConfigurations.TenantOf"/>). A retired one, an absent one and one
/// of another tenant are not there. A kind that cannot be checked, a domain that answers no state, and a read that fails are failures with their own codes, passed up;
/// it never answers that a target exists because it could not tell.
/// </remarks>
public sealed class CitedLinkTargetSource : ILinkTargetSource
{
    private readonly ICitedConfigurations _cited;
    private readonly ILogger<CitedLinkTargetSource> _logger;

    /// <summary>Initializes a new instance of the <see cref="CitedLinkTargetSource"/> class.</summary>
    /// <param name="cited">Asks the owning domain's provider where a target stands.</param>
    /// <param name="logger">The logger.</param>
    public CitedLinkTargetSource(ICitedConfigurations cited, ILogger<CitedLinkTargetSource>? logger = null)
    {
        _cited = cited;
        _logger = logger ?? NullLogger<CitedLinkTargetSource>.Instance;
    }

    /// <inheritdoc />
    public IReadOnlyList<string> Kinds => [.. DocumentLinkTargetKinds.All().Select(kind => kind.Name)];

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<bool>> Exists(Guid tenantId, Guid organizationId, string targetKind, Guid targetId, CancellationToken cancellationToken = default)
    {
        var kind = DocumentLinkTargetKinds.All().FirstOrDefault(option => string.Equals(option.Name, targetKind, StringComparison.OrdinalIgnoreCase));
        if (kind is null)
        {
            return Failure.From(
                DocumentRecordResultCodes.ByName("DocumentLinkTargetKindUnknown"), _logger,
                ResultDetails.Create("TargetKind", targetKind, "Kinds", string.Join(", ", Kinds)));
        }

        var state = await _cited.StateOf(kind.Cites, targetId, cancellationToken).ConfigureAwait(false);
        if (!state.IsSuccess && !state.IsNone)
        {
            return state.PassUp<bool>();
        }

        if (!state.HasSucceeded(out var stood) || stood is null)
        {
            return NotChecked(kind.Name, "its domain answered no state");
        }

        DocumentRecordStoreLog<CitedLinkTargetSource>.LinkTargetChecked(_logger, kind.Name, targetId, organizationId, stood.Name);
        if (ReferenceEquals(stood, CitedStates.Unchecked))
        {
            return NotChecked(kind.Name, "the kind states no domain to check a target in");
        }

        if (!ReferenceEquals(stood, CitedStates.Current))
        {
            return Result<bool>.Succeeded(false);
        }

        // The tenant is stated by the member's own row, not left to who is reading: a caller in system context, a platform operator or a cross-tenant grant sees
        // other tenants' rows, and a link stays inside the organization's tenant.
        var tenant = await _cited.TenantOf(kind.Cites, targetId, cancellationToken).ConfigureAwait(false);
        return tenant.HasSucceeded(out var tenantOwner)
            ? Result<bool>.Succeeded(tenantOwner == tenantId)
            : tenant.PassUp<bool>();
    }

    [ReturnsResultCodes(90450)]
    private Result<bool> NotChecked(string targetKind, string reason) =>
        Failure.From(
            DocumentRecordResultCodes.ByName("DocumentLinkTargetNotChecked"), _logger, ResultDetails.Create("TargetKind", targetKind, "Reason", reason));
}
