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
/// A stated key always begins with the tenant's id and a colon, so no template can leave the tenant out and two tenants never meet on one text. A write key is the connection, the path and the
/// container, joined by slashes; the database compares it without regard to case. A cap key names the pipeline. A key made from a part that is missing is a coded failure: nothing completes it.
/// </remarks>
public static class PipelineRunClaimKeys
{
    [FormatLimit("the ClaimKey columns of etl.PipelineRunClaim and etl.PipelineKeyHold are NVARCHAR(400), which hold the first 400 UTF-16 units of a longer key")]
    private const int StoredClaimKeyLength = 400;

    /// <summary>Builds the key of a table or file a run writes.</summary>
    /// <param name="connection">The connection that holds it.</param>
    /// <param name="path">The path in the data store.</param>
    /// <param name="container">The table or file.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns>The key, or the failure naming the part that is missing.</returns>
    public static IGenericResult<PipelineRunClaimKey> Write(string connection, string path, string container, ILogger logger)
    {
        if (string.IsNullOrWhiteSpace(connection))
            return GenericResult<PipelineRunClaimKey>.Failure(PipelineRunClaimLog.WriteKeyPartMissing(logger, "connection"));
        if (string.IsNullOrWhiteSpace(path))
            return GenericResult<PipelineRunClaimKey>.Failure(PipelineRunClaimLog.WriteKeyPartMissing(logger, "path"));
        if (string.IsNullOrWhiteSpace(container))
            return GenericResult<PipelineRunClaimKey>.Failure(PipelineRunClaimLog.WriteKeyPartMissing(logger, "container"));

        return GenericResult<PipelineRunClaimKey>.Success(new PipelineRunClaimKey(ClaimKeyTypes.ByName("WriteKey"), $"{connection}/{path}/{container}", null));
    }

    /// <summary>Builds the key of a table or file as the scheduler names it: the connection, the path and the container joined by slashes (FDW-6939).</summary>
    /// <param name="key">The key the scheduler works out for what the run writes.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns>The key, or the failure when it has no text.</returns>
    public static IGenericResult<PipelineRunClaimKey> WriteOf(string key, ILogger logger)
        => string.IsNullOrWhiteSpace(key)
            ? GenericResult<PipelineRunClaimKey>.Failure(PipelineRunClaimLog.WriteKeyPartMissing(logger, "key"))
            : GenericResult<PipelineRunClaimKey>.Success(new PipelineRunClaimKey(ClaimKeyTypes.ByName("WriteKey"), key, null));

    /// <summary>Builds the one key of a run whose writes cannot be told (FDW-6939); it conflicts with every other claim in the operational database.</summary>
    /// <returns>The key.</returns>
    public static PipelineRunClaimKey Exclusive()
        => new(ClaimKeyTypes.ByName("Exclusive"), "*", null);

    /// <summary>Builds a key the pipeline states, always beginning with the tenant's id.</summary>
    /// <param name="tenantId">The tenant the run acts for.</param>
    /// <param name="expandedKey">The pipeline's key template, expanded for this run.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns>The key, or the failure naming what is missing.</returns>
    public static IGenericResult<PipelineRunClaimKey> Stated(Guid tenantId, string expandedKey, ILogger logger)
    {
        if (tenantId == Guid.Empty)
            return GenericResult<PipelineRunClaimKey>.Failure(PipelineRunClaimLog.TenantMissing(logger));
        if (string.IsNullOrWhiteSpace(expandedKey))
            return GenericResult<PipelineRunClaimKey>.Failure(PipelineRunClaimLog.StatedKeyTextMissing(logger));

        return GenericResult<PipelineRunClaimKey>.Success(new PipelineRunClaimKey(ClaimKeyTypes.ByName("StatedKey"), string.Concat(TenantPrefix(tenantId), expandedKey), null));
    }

    // A claim key as the operational database holds it (FDW-8087): the procedures cut a longer key to the column's width, so a read of stored keys asks for, and matches on, the cut text.
    internal static string StoredForm(string claimKey) => claimKey.Length > StoredClaimKeyLength ? claimKey[..StoredClaimKeyLength] : claimKey;

    /// <summary>Reads back the key a pipeline states from a stated claim key of a tenant (FDW-8012): what follows the tenant's id and the colon that <see cref="Stated"/> begins it with.</summary>
    /// <param name="tenantId">The tenant the claim key is of.</param>
    /// <param name="claimKey">The claim key, as it is stored.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns>The key as the pipeline states it, or the failure when the stored key does not begin with the tenant's id.</returns>
    public static IGenericResult<string> TextOf(Guid tenantId, string claimKey, ILogger logger)
    {
        var begins = TenantPrefix(tenantId);
        return claimKey.Length > begins.Length && claimKey.StartsWith(begins, StringComparison.OrdinalIgnoreCase)
            ? GenericResult<string>.Success(claimKey[begins.Length..])
            : GenericResult<string>.Failure(PipelineRunClaimLog.StoredKeyNotTenants(logger, claimKey, tenantId));
    }

    private static string TenantPrefix(Guid tenantId) => string.Concat(tenantId.ToString("D", CultureInfo.InvariantCulture), ":");

    /// <summary>Builds the cap key of a pipeline.</summary>
    /// <param name="pipelineId">The pipeline.</param>
    /// <param name="cap">How many of its runs may be claimed at once; at least 1.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns>The key, or the failure naming the cap.</returns>
    public static IGenericResult<PipelineRunClaimKey> PipelineCap(Guid pipelineId, int cap, ILogger logger)
        => cap < 1
            ? GenericResult<PipelineRunClaimKey>.Failure(PipelineRunClaimLog.CapNotPositive(logger, cap))
            : GenericResult<PipelineRunClaimKey>.Success(new PipelineRunClaimKey(ClaimKeyTypes.ByName("PipelineCap"), pipelineId.ToString("D", CultureInfo.InvariantCulture), cap));
}
