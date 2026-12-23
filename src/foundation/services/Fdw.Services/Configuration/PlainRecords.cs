using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;

namespace Fdw.Services.Configuration;

/// <summary>Answers a domain's own records as the plain record they are, for a caller that needs only a name and an Id (FDW-9999).</summary>
/// <remarks>
/// A domain that gets a record of its own keeps answering <c>IDomainRecordProvider&lt;DomainConfiguration&gt;</c> with these, so its callers do not change: the rows are the same rows.
/// </remarks>
public static class PlainRecords
{
    /// <summary>A page of a domain's records, as plain records.</summary>
    /// <typeparam name="TDomain">The domain's record.</typeparam>
    /// <param name="page">The page read, or the failure of its read.</param>
    /// <param name="cancellationToken">A token to cancel the reading of the rows.</param>
    /// <returns>The same rows, or the same failure.</returns>
    public static IGenericResult<ConfigurationPage<DomainConfiguration>> Of<TDomain>(IGenericResult<ConfigurationPage<TDomain>> page, CancellationToken cancellationToken = default)
        where TDomain : DomainConfiguration
        => page.IsFailure || page.Value is not { } read
            ? page.ToNewResult<ConfigurationPage<DomainConfiguration>>()
            : GenericResult<ConfigurationPage<DomainConfiguration>>.Success(
                new ConfigurationPage<DomainConfiguration>(read.Skip, read.Take, read.HasMore, report => Rows(read, report, cancellationToken), read.Total));

    /// <summary>A domain's records, as plain records.</summary>
    /// <typeparam name="TDomain">The domain's record.</typeparam>
    /// <param name="records">The records read, or the failure of their read.</param>
    /// <returns>The same records, or the same failure.</returns>
    public static IGenericResult<IReadOnlyList<DomainConfiguration>> Of<TDomain>(IGenericResult<IReadOnlyList<TDomain>> records)
        where TDomain : DomainConfiguration
        => records.IsFailure || records.Value is not { } found
            ? records.ToNewResult<IReadOnlyList<DomainConfiguration>>()
            : GenericResult<IReadOnlyList<DomainConfiguration>>.Success(found);

    // A failure the page meets while it is read is reported on the plain page too.
    private static async IAsyncEnumerable<DomainConfiguration> Rows<TDomain>(
        ConfigurationPage<TDomain> read, Action<IGenericResult> report, [EnumeratorCancellation] CancellationToken ct = default)
        where TDomain : DomainConfiguration
    {
        await foreach (var record in read.Items.WithCancellation(ct).ConfigureAwait(false))
        {
            yield return record;
        }

        if (read.Outcome.IsFailure)
        {
            report(read.Outcome);
        }
    }
}
