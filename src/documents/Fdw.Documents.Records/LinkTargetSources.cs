using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Documents.Records.Abstractions.Links;
using Fdw.Documents.Records.Abstractions.Results;
using Fdw.Documents.Records.Logging;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Documents.Records;

/// <summary>
/// FDW's check that every link target kind is answered by one place (FDW-8979): a kind two sources claim, or a source claims that the connection answers, is refused
/// with <c>DocumentLinkTargetKindClaimedTwice</c> and never merged.
/// </summary>
public static class LinkTargetSources
{
    /// <summary>Checks that no kind has two answerers.</summary>
    /// <param name="sources">The registered sources.</param>
    /// <param name="connectionKinds">The kinds the organization's DocumentRecord connection answers; empty when only the sources are checked, as at registration.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>Success, or the refusal for the first kind with two answerers, naming the kind and its sources.</returns>
    [ReturnsResultCodes(40454)]
    public static Result Check(IEnumerable<ILinkTargetSource> sources, IReadOnlyList<string> connectionKinds, ILogger logger)
    {
        var claims = sources
            .SelectMany(source => source.Kinds.Select(kind => (Kind: kind, Source: source.GetType().Name)))
            .Concat(connectionKinds.Select(kind => (Kind: kind, Source: "the DocumentRecord connection")))
            .GroupBy(claim => claim.Kind, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(group => group.Count() > 1);

        if (claims is null)
        {
            return Result.Succeeded();
        }

        var named = string.Join(", ", claims.Select(claim => claim.Source));
        return Failure.From(
            DocumentRecordResultCodes.ByName("DocumentLinkTargetKindClaimedTwice"),
            logger,
            ResultDetails.Create("TargetKind", claims.Key, "Sources", named));
    }
}
