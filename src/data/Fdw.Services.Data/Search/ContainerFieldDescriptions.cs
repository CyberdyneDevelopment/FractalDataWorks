using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;

namespace Fdw.Services.Data.Search;

/// <summary>
/// The description of the fields of the containers of data stores, which is kept in the descriptions table under the description type <c>DataContainerField</c> and not in a column of
/// <c>data.DataContainerField</c> (FDW-6589): the search of the fields asks it for the condition that a field's description holds a text, tested in the search's own queries (FDW-8149), and what each hit is described by.
/// </summary>
internal sealed class ContainerFieldDescriptions : IRowDescriptions
{
    private const string FieldType = DataContainerFieldDescriptionType.OptionName;

    // A field is the thing of its description by its logical Id.
    private const string IdField = "Id";

    private readonly IDescriptionReader _reader;
    private readonly IDescriptionQueries _queries;

    public ContainerFieldDescriptions(IDescriptionReader reader, IDescriptionQueries queries)
    {
        _reader = reader;
        _queries = queries;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<IFilterNode>> DescribedBy(string text, CancellationToken cancellationToken = default)
        => _queries.Describing(IdField, FieldType, new DomainSearch(text, FilterOperators.ByName("Contains")), cancellationToken);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyDictionary<Guid, string>>> TextsOf(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken = default)
    {
        var read = await _reader.ReadMany(FieldType, DescriptionTextSubType.OptionName, ids, cancellationToken).ConfigureAwait(false);
        return !read.HasSucceeded(out var readValue)
            ? read.PassUp<IReadOnlyDictionary<Guid, string>>()
            : Result<IReadOnlyDictionary<Guid, string>>.Succeeded(readValue!.ToDictionary(entry => entry.Key, entry => entry.Value.Text));
    }
}
