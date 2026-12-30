using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections;
using Fdw.Collections.Attributes;
using Fdw.Documents.Records.Abstractions;
using Fdw.Documents.Records.Abstractions.Definitions;
using Fdw.Documents.Records.Abstractions.Results;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Documents.Records.Endpoints;

/// <summary>
/// A kind of document definition: it reads the rows that bear on an organization, and saves and removes one at the organization or its tenant.
/// The routes call these and never test which kind they have.
/// </summary>
[ExcludeFromCodeCoverage]
public abstract class DocumentDefinitionKindBase : TypeOptionBase<DocumentDefinitionKindBase>, IDocumentDefinitionKind
{
    /// <summary>Initializes the kind with its name, one of <see cref="DefinitionKinds"/>.</summary>
    /// <param name="name">The kind's name.</param>
    protected DocumentDefinitionKindBase(string name)
        : base(name)
    {
    }

    /// <summary>Reads every row of the kind that bears on the organization, each with the level that holds it and whether it is in force.</summary>
    /// <param name="store">The organization's document records.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The rows, or the reason they could not be read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public abstract Task<Result<IReadOnlyList<DocumentDefinitionResponse>>> Read(IDocumentRecordStore store, ILogger logger, CancellationToken cancellationToken);

    /// <summary>Saves a definition of the kind from the body of a call.</summary>
    /// <param name="store">The organization's document records.</param>
    /// <param name="atTenant">Whether the tenant holds it rather than the organization.</param>
    /// <param name="body">The definition, shaped by the kind.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <param name="cancellationToken">Cancels the save.</param>
    /// <returns>The definition as saved, or the reason it was not.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public abstract Task<Result<object>> Save(IDocumentRecordStore store, bool atTenant, JsonElement body, ILogger logger, CancellationToken cancellationToken);

    /// <summary>Removes a definition of the kind.</summary>
    /// <param name="store">The organization's document records.</param>
    /// <param name="atTenant">Whether the tenant holds it rather than the organization.</param>
    /// <param name="definitionId">The definition's public id.</param>
    /// <param name="cancellationToken">Cancels the removal.</param>
    /// <returns>Success, or the reason it was not removed.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public abstract Task<Result> Remove(IDocumentRecordStore store, bool atTenant, Guid definitionId, CancellationToken cancellationToken);
}
