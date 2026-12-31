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

/// <summary>A kind of document definition carried by one interface and one wire shape.</summary>
/// <typeparam name="T">The definition's interface.</typeparam>
/// <typeparam name="TPayload">Its wire shape.</typeparam>
[ExcludeFromCodeCoverage]
public abstract class DocumentDefinitionKind<T, TPayload> : DocumentDefinitionKindBase
    where T : IScopedDefinition
    where TPayload : ScopedDefinitionPayload, T
{
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);

    /// <summary>Initializes the kind with its name, one of <see cref="DefinitionKinds"/>.</summary>
    /// <param name="name">The kind's name.</param>
    protected DocumentDefinitionKind(string name)
        : base(name)
    {
    }

    /// <summary>Gets the kind's definitions in a store.</summary>
    /// <param name="store">The store.</param>
    /// <returns>The kind's seam.</returns>
    protected abstract IDocumentDefinitions<T> Of(IDocumentRecordStore store);

    /// <summary>Copies a definition to its wire shape.</summary>
    /// <param name="definition">The definition.</param>
    /// <returns>The copy.</returns>
    protected abstract TPayload Copy(T definition);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result<IReadOnlyList<DocumentDefinitionResponse>>> Read(IDocumentRecordStore store, ILogger logger, CancellationToken cancellationToken)
    {
        var rows = await Of(store).Rows(store.TenantId, store.OrganizationId, cancellationToken).ConfigureAwait(false);
        if (!rows.HasSucceeded(out var rowsValue) || rowsValue is null)
        {
            return rows.PassUp<IReadOnlyList<DocumentDefinitionResponse>>();
        }

        var inForce = ScopedDefinitions.All(rowsValue, store.TenantId, store.OrganizationId, logger);
        if (!inForce.HasSucceeded(out var inForceValue) || inForceValue is null)
        {
            return inForce.PassUp<IReadOnlyList<DocumentDefinitionResponse>>();
        }

        var chosen = new HashSet<Guid>(inForceValue.Select(effective => effective.Definition.Id));
        IReadOnlyList<DocumentDefinitionResponse> listed = rowsValue
            .Select(row => new DocumentDefinitionResponse { Level = LevelOf(row), InForce = chosen.Contains(row.Id), Definition = Copy(row) })
            .ToList();
        return Result<IReadOnlyList<DocumentDefinitionResponse>>.Succeeded(listed);
    }

    /// <summary>Gets the first thing wrong with a body that read, which a kind whose payload names kinds of its own checks against their collections.</summary>
    /// <param name="payload">The body.</param>
    /// <returns>The problem, or null when the body is fit to save.</returns>
    protected virtual string? Problem(TPayload payload) => null;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result<object>> Save(IDocumentRecordStore store, bool atTenant, JsonElement body, ILogger logger, CancellationToken cancellationToken)
    {
        TPayload? sent;
        try
        {
            sent = body.Deserialize<TPayload>(Wire);
        }
        catch (JsonException read)
        {
            return BodyInvalid(read.Message, logger);
        }

        if (sent is null)
        {
            return BodyInvalid("the body is empty", logger);
        }

        if (Problem(sent) is { } problem)
        {
            return BodyInvalid(problem, logger);
        }

        var placed = (TPayload)(sent with
        {
            Id = sent.Id == Guid.Empty ? Guid.CreateVersion7() : sent.Id,
            TenantId = store.TenantId,
            OrganizationId = atTenant ? null : store.OrganizationId,
        });
        var saved = await Of(store).Save(placed, cancellationToken).ConfigureAwait(false);
        return saved.IsSuccess ? Result<object>.Succeeded(placed) : saved.PassUp<object>();
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override Task<Result> Remove(IDocumentRecordStore store, bool atTenant, Guid definitionId, CancellationToken cancellationToken) =>
        Of(store).Remove(store.TenantId, atTenant ? null : store.OrganizationId, definitionId, cancellationToken);

    private static string LevelOf(T row) =>
        row.OrganizationId is not null ? DefinitionLevels.Organization : row.TenantId is not null ? DefinitionLevels.Tenant : DefinitionLevels.Platform;

    [ReturnsResultCodes(20459)]
    private Result<object> BodyInvalid(string reason, ILogger logger) =>
        Failure.From(
            DocumentRecordResultCodes.ByName("DocumentDefinitionBodyInvalid"),
            logger,
            ResultDetails.Create("Kind", Name, "Reason", reason));
}
