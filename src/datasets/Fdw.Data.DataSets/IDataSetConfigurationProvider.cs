using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;

namespace Fdw.Data.DataSets.Abstractions;

/// <summary>Supplies the configured data sets.</summary>
/// <remarks>
/// The DataSet domain's configuration interface. Distinct from IDataSetProvider, which hands out
/// runtime data sets, and from DataSetProvider, which is the domain's platform service provider
/// and reads its configuration through this. A list or lookup of data sets reads a page of domain records,
/// one query on the domain table (FDW-4636). The data set list reads the data sets its selections keep as a set, without their texts, and composes only the page
/// it shows with the member page read (FDW-8332).
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IDataSetConfigurationProvider
    : IDomainConfigurationProvider<IDataSetImplementationConfiguration>,
      IDomainRecordProvider<DomainConfiguration>,
      IDomainMemberPageProvider<IDataSetImplementationConfiguration>
{
    /// <summary>Reads the data sets with these Ids, composed, in the same statements for each key chunk of them, never one at a time (FDW-8015, FDW-8332).</summary>
    /// <param name="ids">The data sets' durable Ids, any number: they are read the gateway's key chunk at a time.</param>
    /// <param name="levels">How many levels of children to read.</param>
    /// <param name="options">Whether the members another domain supplies, such as the description, are filled.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The data sets found, read as the caller: one the caller cannot see, that is not there or that has no implementation row is absent.</returns>
    Task<Result<IReadOnlyList<IDataSetImplementationConfiguration>>> Get(
        IReadOnlyCollection<Guid> ids, int levels, ConfigurationReadOptions options, CancellationToken cancellationToken = default);
}
