using System;
using System.Globalization;
using Fdw.Conventions;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.OptionTypes;
using Fdw.Services.Etl.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Execution.Claims;

/// <summary>
/// Builds the keys a pipeline run claims (FDW-6629). The one place a key's text is made, so the claim and the hold that looks a key up build it the same way.
/// </summary>
/// <remarks>
/// A stated key always begins with the tenant's id and a colon, so no template can leave the tenant out and two tenants never meet on one text. A cap key names the pipeline. A key made from a part that is missing is a coded failure: nothing completes it.
/// </remarks>
public static class PipelineRunClaimKeys
{
    [FormatLimit("the ClaimKey columns of etl.PipelineRunClaim and etl.PipelineKeyHold are NVARCHAR(400), which hold the first 400 UTF-16 units of a longer key")]
    private const int StoredClaimKeyLength = 400;

    /// <summary>Builds a key the pipeline states, always beginning with the tenant's id.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="tenantId">The tenant the run acts for.</param>
    /// <param name="expandedKey">The pipeline's key template, expanded for this run.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns>The key, or the failure naming what is missing.</returns>
    [ReturnsResultCodeRange(60861, 60862)]
    public static Result<PipelineRunClaimKey> Stated<TOwner>(Guid tenantId, string expandedKey, ILogger<TOwner> logger)
    {
        if (tenantId == Guid.Empty)
            return Failure.From(PipelineRunClaimLog<TOwner>.TenantMissing(logger));
        if (string.IsNullOrWhiteSpace(expandedKey))
            return Failure.From(PipelineRunClaimLog<TOwner>.StatedKeyTextMissing(logger));

        return Result<PipelineRunClaimKey>.Succeeded(new PipelineRunClaimKey(ClaimKeyTypes.ByName("StatedKey"), string.Concat(TenantPrefix(tenantId), expandedKey), null));
    }

    // A claim key as the operational database holds it (FDW-8087): the procedures cut a longer key to the column's width, so a read of stored keys asks for, and matches on, the cut text.
    internal static string StoredForm(string claimKey) => claimKey.Length > StoredClaimKeyLength ? claimKey[..StoredClaimKeyLength] : claimKey;

    /// <summary>Reads back the key a pipeline states from a stated claim key of a tenant (FDW-8012): what follows the tenant's id and the colon that <see cref="Stated"/> begins it with.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="tenantId">The tenant the claim key is of.</param>
    /// <param name="claimKey">The claim key, as it is stored.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns>The key as the pipeline states it, or the failure when the stored key does not begin with the tenant's id.</returns>
    [ReturnsResultCodes(60882)]
    public static Result<string> TextOf<TOwner>(Guid tenantId, string claimKey, ILogger<TOwner> logger)
    {
        var begins = TenantPrefix(tenantId);
        return claimKey.Length > begins.Length && claimKey.StartsWith(begins, StringComparison.OrdinalIgnoreCase)
            ? Result<string>.Succeeded(claimKey[begins.Length..])
            : Failure.From(PipelineRunClaimLog<TOwner>.StoredKeyNotTenants(logger, claimKey, tenantId));
    }

    private static string TenantPrefix(Guid tenantId) => string.Concat(tenantId.ToString("D", CultureInfo.InvariantCulture), ":");

    /// <summary>Builds the cap key of a pipeline.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="pipelineId">The pipeline.</param>
    /// <param name="cap">How many of its runs may be claimed at once; at least 1.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns>The key, or the failure naming the cap.</returns>
    [ReturnsResultCodes(60864)]
    public static Result<PipelineRunClaimKey> PipelineCap<TOwner>(Guid pipelineId, int cap, ILogger<TOwner> logger)
        => cap < 1
            ? Failure.From(PipelineRunClaimLog<TOwner>.CapNotPositive(logger, cap))
            : Result<PipelineRunClaimKey>.Succeeded(new PipelineRunClaimKey(ClaimKeyTypes.ByName("PipelineCap"), pipelineId.ToString("D", CultureInfo.InvariantCulture), cap));
}
