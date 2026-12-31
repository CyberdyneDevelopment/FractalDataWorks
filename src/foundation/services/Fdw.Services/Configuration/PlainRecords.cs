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
    [ReturnsResultCodes(91010)]
    [ReturnsCodesOfArgument(nameof(page))]
    public static Result<ConfigurationPage<DomainConfiguration>> Of<TDomain>(Result<ConfigurationPage<TDomain>> page, CancellationToken cancellationToken = default)
        where TDomain : DomainConfiguration
        => !page.HasSucceeded(out var pageValue) || pageValue is not { } read
            ? page.PassUp<ConfigurationPage<DomainConfiguration>>()
            : Result<ConfigurationPage<DomainConfiguration>>.Succeeded(
                new ConfigurationPage<DomainConfiguration>(read.Skip, read.Take, read.HasMore, report => Rows(read, report, cancellationToken), read.Total));

    /// <summary>A domain's records, as plain records.</summary>
    /// <typeparam name="TDomain">The domain's record.</typeparam>
    /// <param name="records">The records read, or the failure of their read.</param>
    /// <returns>The same records, or the same failure.</returns>
    [ReturnsResultCodes(91010)]
    [ReturnsCodesOfArgument(nameof(records))]
    public static Result<IReadOnlyList<DomainConfiguration>> Of<TDomain>(Result<IReadOnlyList<TDomain>> records)
        where TDomain : DomainConfiguration
        => !records.HasSucceeded(out var recordsValue) || recordsValue is not { } found
            ? records.PassUp<IReadOnlyList<DomainConfiguration>>()
            : Result<IReadOnlyList<DomainConfiguration>>.Succeeded(found);

    // A failure the page meets while it is read is reported on the plain page too.
    private static async IAsyncEnumerable<DomainConfiguration> Rows<TDomain>(
        ConfigurationPage<TDomain> read, Action<Result> report, [EnumeratorCancellation] CancellationToken ct = default)
        where TDomain : DomainConfiguration
    {
        await foreach (var record in read.Items.WithCancellation(ct).ConfigureAwait(false))
        {
            yield return record;
        }

        if (!read.Outcome.IsSuccess)
        {
            report(read.Outcome);
        }
    }
}
