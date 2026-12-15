using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Settings.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Settings;

/// <summary>
/// Tells a setting nobody states from a broken one (FDW-8119). A member read leaves out a record that has no value row, so where no value row was
/// found the record itself is asked for, by the name every writer gives it: the setting's own name for the server, <c>{tenant}/{setting}</c> for a
/// tenant, <c>{tenant}/{role}/{setting}</c> for a role and <c>{organization}/{setting}</c> for an organization.
/// </summary>
internal static class SettingRecords
{
    /// <summary>Succeeds only where no record of the name exists.</summary>
    /// <param name="records">The records of one level's settings.</param>
    /// <param name="recordName">The record's name.</param>
    /// <param name="logger">The logger a broken record is written to.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>Success when there is no record; the read's own failure when it fails; a failure when a record is there with no value row.</returns>
    internal static async Task<IGenericResult> RequireNone(
        IDomainRecordProvider<DomainConfiguration> records, string recordName, ILogger logger, CancellationToken cancellationToken)
    {
        var read = await records.Get(Named(recordName), cancellationToken).ConfigureAwait(false);
        if (read.IsFailure || read.Value is not { } page)
        {
            return read.ToNewResult<bool>();
        }

        var found = await page.Items.ToListAsync(cancellationToken).ConfigureAwait(false);
        if (page.Outcome.IsFailure)
        {
            return page.Outcome;
        }

        return found.Count > 0 ? GenericResult.Failure(SettingsLog.SettingRecordWithoutValue(logger, recordName)) : GenericResult.Success();
    }

    // The records that carry the name: current rows only, which is what a domain query reads.
    private static DomainQuery Named(string recordName) => new(
        new FilterExpression
        {
            Root = new FilterCondition
            {
                PropertyName = nameof(DomainConfiguration.Name),
                Operator = FilterOperators.ByName("Equal"),
                Value = recordName,
            },
        },
        null,
        0,
        1,
        false,
        null);
}
