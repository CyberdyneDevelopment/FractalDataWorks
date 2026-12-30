using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions.Results;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Endpoints.Logging;
using Fdw.Web.RestEndpoints.Crud;
using Fdw.Services.Outbound;
using Microsoft.Extensions.Logging;
using Fdw.Services.Data.DataStores;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// Generic base endpoint for adding a container to an existing data store path.
/// POST datastores/{name}/containers
/// </summary>
public abstract class AddDataStoreContainerEndpointBase : CrudCreateEndpointBase<AddDataStoreContainerRequest, DataStoreContainerResponse>
{
    private readonly IDataStoreConfigurationProvider _dataStoreProvider;
    private readonly IConnectionConfigurationProvider _connectionProvider;

    /// <summary>Initializes a new instance of the <see cref="AddDataStoreContainerEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="dataStoreProvider">Reads and saves the data store the container is added to.</param>
    /// <param name="connectionProvider">Reads the connection of the data store, which the container's own paging is checked against (FDW-5562).</param>
    protected AddDataStoreContainerEndpointBase(
        ILogger<AddDataStoreContainerEndpointBase> logger, IDataStoreConfigurationProvider dataStoreProvider, IConnectionConfigurationProvider connectionProvider) : base(logger)
    {
        _dataStoreProvider = dataStoreProvider;
        _connectionProvider = connectionProvider;
    }

    /// <summary>Gets the resource name used for route and policy generation.</summary>
    protected override string ResourceName => "datastores";

    /// <inheritdoc />
    /// <remarks>
    /// <see cref="IDataStoreWrites"/> decides (FDW-6968): a path or container a workspace owns at its owner's scope (or by the platform
    /// administrator's recorded override), so a member of the owner who
    /// holds no store permission may change it; everything else by the store's rule, the <c>datastores:write</c> permission it asks as before.
    /// </remarks>
    protected override bool ResourceDecidesAccess => true;

    /// <summary>Gets the nested-resource route.</summary>
    protected override string Route => "/datastores/{Name}/containers";

    /// <summary>Returns the container name as the resource identifier for duplicate-check logging.</summary>
    protected override string GetResourceName(AddDataStoreContainerRequest request) => request.ContainerName;

    /// <summary>
    /// Existence and duplicate-container checks are delegated to the provider's AddContainer method.
    /// Always returns false so the CrudCreateEndpointBase lifecycle proceeds to Create.
    /// </summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override Task<Result<bool>> CheckExists(AddDataStoreContainerRequest request, CancellationToken ct)
        => Task.FromResult(Result<bool>.Succeeded(false));

    /// <summary>Delegates persistence to IDataStoreConfigurationProvider.AddContainer, which enforces
    /// store-exists, path-exists, and no-duplicate-name invariants before writing.</summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<DataStoreContainerResponse>> Create(AddDataStoreContainerRequest request, CancellationToken ct)
    {
        var invalid = RefuseInvalid(request);
        if (!invalid.IsSuccess) return invalid.PassUp<DataStoreContainerResponse>();

        var container = ContainerOf(request);

        // A container hangs from a path, which hangs from the store, so the write is a save of the
        // store carrying it. The store-exists and path-exists invariants the old AddContainer
        // enforced are stated here, where the rows they are about are in hand.
        var storeResult = await WritableStore(request.Name, ct).ConfigureAwait(false);
        if (!storeResult.HasSucceeded(out var storeResultValue))
            return storeResult.PassUp<DataStoreContainerResponse>();

        var store = storeResultValue!;
        var path = store.Paths.FirstOrDefault(
            p => string.Equals(p.Name, request.PathName, StringComparison.OrdinalIgnoreCase));
        if (path is null)
            return Failure.From(DataStoreEndpointLog<CrudCreateEndpointBase<AddDataStoreContainerRequest, DataStoreContainerResponse>>.PathNotFoundInDataStore(Logger, request.PathName, request.Name));

        if (path.Containers.Any(c => string.Equals(c.Name, container.Name, StringComparison.OrdinalIgnoreCase)))
            return Failure.From(DataStoreEndpointLog<CrudCreateEndpointBase<AddDataStoreContainerRequest, DataStoreContainerResponse>>.ContainerAlreadyExists(Logger, container.Name, request.PathName, request.Name));

        // An absolute address in the container's name or write endpoint would replace the connection's own address (FDW-9244).
        var addressed = await StatedAddressGate.Admit(
            _connectionProvider, store.ConnectionId, store.Name, [request.ContainerName, request.WriteEndpoint], Resolve<IOutboundAddressPolicy>, Logger, ct).ConfigureAwait(false);
        if (addressed.IsFailure || addressed.IsCancelled)
            return addressed.PassUp<DataStoreContainerResponse>();

        if (DataStoreContainerBuilder.IdRefusal(container.Name, container.Id, Logger) is { IsSuccess: false } unidentified)
            return unidentified.PassUp<DataStoreContainerResponse>();

        var named = DataStoreContainerBuilder.NameRefusal(
            container.Name, container.Format, DataStoreTypes.ByName(store.Implementation).AddressesContainersAsFiles, Logger);
        if (!named.IsSuccess)
            return named.PassUp<DataStoreContainerResponse>();

        var keysResult = BuildKeys(request, container, store);
        if (!keysResult.HasSucceeded(out var keys))
            return keysResult.PassUp<DataStoreContainerResponse>();
        container.Keys = keys!;

        var paged = await ApplyPaging(request, container, store, ct).ConfigureAwait(false);
        if (!paged.IsSuccess)
            return paged.PassUp<DataStoreContainerResponse>();

        // Asked before the write, so a container is never made and then answered as a failure: it has no owner of its own yet, and what the caller
        // may do about it is decided at the scope its path gives it.
        var response = BuildResponse(container);
        var shown = await DataStoreItemOwnerReads.Show(
            Resolve<IDataStoreItemOwnership>(),
            [DataStoreItemOwnerReads.Container(store.Id, store.Name, path.Id, path.Name, container.Id, container.Name, response)], ct).ConfigureAwait(false);
        if (!shown.IsSuccess)
            return shown.PassUp<DataStoreContainerResponse>();

        path.Containers.Add(container);

        var addResult = await Resolve<IDataStoreWrites>()
            .UpdateStore(store, ct)
            .ConfigureAwait(false);
        if (!addResult.IsSuccess)
            return addResult.PassUp<DataStoreContainerResponse>();

        DataStoreEndpointLog<CrudCreateEndpointBase<AddDataStoreContainerRequest, DataStoreContainerResponse>>.ContainerAdded(Logger, request.ContainerName, request.PathName, request.Name);

        return Result<DataStoreContainerResponse>.Succeeded(response);
    }

    // The store a container is added to, once the caller's tenant has been asked: before anything is said about the store, so a refusal that names its paths, its type or
    // its connection cannot tell a caller what a store it may not change is made of (FDW-5562).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IDataStoreImplementationConfiguration>> WritableStore(string name, CancellationToken ct)
    {
        var found = await PermittedDataStore.Find(_dataStoreProvider, name, ct).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue)) return found.PassUp<IDataStoreImplementationConfiguration>();

        return foundValue is { } store
            ? Result<IDataStoreImplementationConfiguration>.Succeeded(store)
            : Failure.From(DataStoreEndpointLog<CrudCreateEndpointBase<AddDataStoreContainerRequest, DataStoreContainerResponse>>.DataStoreNotFound(Logger, name));
    }

    // The container a request describes, before it is checked against its store: every setting the request states, and its fields.
    private static DataContainerConfiguration ContainerOf(AddDataStoreContainerRequest request)
    {
        return new DataContainerConfiguration
        {
            Id = request.Id,
            Name = request.ContainerName,
            TypeId = request.ContainerType,
            Format = request.Format,
            RecordSelector = request.RecordSelector,
            FlattenNestedObjects = request.FlattenNestedObjects,
            FlattenSeparator = request.FlattenSeparator,
            HasHeader = request.HasHeader,
            Separator = request.Separator,
            SheetName = request.SheetName,
            ContinueOnError = request.ContinueOnError,
            PropertyNameCaseInsensitive = request.PropertyNameCaseInsensitive,
            SkipValidation = request.SkipValidation,
            UseElementContent = request.UseElementContent,
            IncludeAttributes = request.IncludeAttributes,
            RootElementName = request.RootElementName,
            RowElementName = request.RowElementName,
            OmitXmlDeclaration = request.OmitXmlDeclaration,
            ContainsQuotedFields = request.ContainsQuotedFields,
            Trim = request.Trim,
            QuoteChar = request.QuoteChar,
            WriteByteOrderMark = request.WriteByteOrderMark,
            NeutralizeFormulas = request.NeutralizeFormulas,
            WriteEndpoint = request.WriteEndpoint,
            WriteMethod = request.WriteMethod,
            WriteContentType = request.WriteContentType,
            ClassificationId = request.ClassificationId,
            Fields = BuildFields(request.Fields),
        };
    }

    /// <summary>
    /// Gives the container the paging the request states for it (FDW-5562), after checking it against the connection of its data store: a container that states
    /// none takes its connection's.
    /// </summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> ApplyPaging(
        AddDataStoreContainerRequest request, DataContainerConfiguration container, IDataStoreImplementationConfiguration store, CancellationToken ct)
    {
        var style = ContainerPagingBuilder.StyleOf(request.PagingStyle);
        var settings = ContainerPagingBuilder.Stated(request.PagingSettings);
        if (style is not null || settings.Count > 0)
        {
            // Paging is judged against the store's connection, so an abstract store, which has none, is refused by name (FDW-8723).
            var connectionId = DataStoreConnection.Of(store.Name, store.ConnectionId, store.Implementation, Logger);
            if (!connectionId.HasSucceeded(out var connectionIdValue)) return connectionId.PassUp();

            var connection = await _connectionProvider.Get(connectionIdValue, ct).ConfigureAwait(false);
            if (!connection.HasSucceeded(out var connectionValue))
                return connection.Caused(DataStoreEndpointLog<CrudCreateEndpointBase<AddDataStoreContainerRequest, DataStoreContainerResponse>>.ConnectionNameUnresolved(Logger, connectionIdValue, store.Name)).WithoutValue();

            if (connectionValue is null)
                return Failure.From(DataStoreEndpointLog<CrudCreateEndpointBase<AddDataStoreContainerRequest, DataStoreContainerResponse>>.ConnectionNameUnresolved(Logger, store.ConnectionId, store.Name));

            var refusal = ContainerPagingBuilder.Refusal(DataStoreTypes.ByName(store.Implementation), connectionValue, container.Name, style, settings, Logger);
            if (!refusal.IsSuccess)
                return refusal;
        }

        ContainerPagingBuilder.Apply(container, style, settings);
        return Result.Succeeded();
    }

    /// <summary>Refuses a request whose classifications, datum types, data types or file options are not ones the system holds.</summary>
    [ReturnsResultCodes(20003, 21002, 21004)]
    [ReturnsResultCodeRange(21019, 21021)]
    [ReturnsResultCodeRange(21023, 21025)]
    private Result RefuseInvalid(AddDataStoreContainerRequest request)
    {
        var classified = DataClassificationValidator.Validate(request.Fields.Select(f => f.ClassificationId).Prepend(request.ClassificationId), Logger);
        if (!classified.IsSuccess) return classified;

        var typed = DatumTypeValidator.Validate(request.Fields.Select(f => f.DatumTypeId), Logger);
        if (!typed.IsSuccess) return typed;

        var dataTyped = DataTypeValidator.Validate(request.Fields.Select(f => f.FrameworkDataType), Logger);
        if (!dataTyped.IsSuccess) return dataTyped;

        var refusal = DataStoreContainerBuilder.FileOptionsRefusal(
            request.ContainerName, request.Format, request.HasHeader, request.Separator, request.SheetName, Logger);
        if (!refusal.IsSuccess) return refusal;

        var choiceRefusal = DataStoreContainerBuilder.FormatChoicesRefusal(request.ContainerName, request.Format, new KeyValuePair<string, object?>[]
            {
                new(nameof(request.ContinueOnError), request.ContinueOnError),
                new(nameof(request.PropertyNameCaseInsensitive), request.PropertyNameCaseInsensitive),
                new(nameof(request.SkipValidation), request.SkipValidation),
                new(nameof(request.UseElementContent), request.UseElementContent),
                new(nameof(request.IncludeAttributes), request.IncludeAttributes),
                new(nameof(request.RootElementName), request.RootElementName),
                new(nameof(request.RowElementName), request.RowElementName),
                new(nameof(request.OmitXmlDeclaration), request.OmitXmlDeclaration),
                new(nameof(request.ContainsQuotedFields), request.ContainsQuotedFields),
                new(nameof(request.Trim), request.Trim),
                new(nameof(request.QuoteChar), request.QuoteChar),
                new(nameof(request.WriteByteOrderMark), request.WriteByteOrderMark),
                new(nameof(request.NeutralizeFormulas), request.NeutralizeFormulas),
            }, Logger);
        if (!choiceRefusal.IsSuccess) return choiceRefusal;

        var target = DataStoreContainerWriteTarget.Refusal(
            request.ContainerName, request.WriteEndpoint, request.WriteMethod, request.WriteContentType, Logger);
        if (!target.IsSuccess) return target;

        return Result.Succeeded();
    }

    /// <summary>Builds the container's field rows from the request, pre-assigning each an Id.</summary>
    /// <remarks>
    /// A key can only name a field this same request defines, and it does so by field name -- the
    /// field has no Id yet anywhere the caller could have read one. Assigning it here, before
    /// BuildKeys runs, is what lets a key resolve that name to a real Id in the same call instead
    /// of needing a second round trip after the fields exist.
    /// </remarks>
    /// <summary>Protected, not private: exercised directly by tests without the provider dependency.</summary>
    protected static List<DataContainerFieldConfiguration> BuildFields(
        IEnumerable<CreateDataStoreContainerFieldRequest> fields) => DataStoreContainerBuilder.Fields(fields);

    /// <summary>Builds the create response from the saved container.</summary>
    private static DataStoreContainerResponse BuildResponse(DataContainerConfiguration container)
    {
        var dto = new DataStoreContainerResponse
        {
            Id = container.Id,
            Name = container.Name,
            ClassificationId = container.ClassificationId,
            Format = container.Format,
            HasHeader = container.HasHeader,
            Separator = container.Separator,
            SheetName = container.SheetName,
            ContinueOnError = container.ContinueOnError,
            PropertyNameCaseInsensitive = container.PropertyNameCaseInsensitive,
            SkipValidation = container.SkipValidation,
            UseElementContent = container.UseElementContent,
            IncludeAttributes = container.IncludeAttributes,
            RootElementName = container.RootElementName,
            RowElementName = container.RowElementName,
            OmitXmlDeclaration = container.OmitXmlDeclaration,
            ContainsQuotedFields = container.ContainsQuotedFields,
            Trim = container.Trim,
            QuoteChar = container.QuoteChar,
            WriteByteOrderMark = container.WriteByteOrderMark,
            NeutralizeFormulas = container.NeutralizeFormulas,
            WriteEndpoint = container.WriteEndpoint,
            WriteMethod = container.WriteMethod,
            WriteContentType = container.WriteContentType,
            HasPagingOverride = !string.IsNullOrWhiteSpace(container.PagingStyle),
            PagingStyle = container.PagingStyle,
            Fields = container.Fields.Select(f => new DataStoreFieldResponse
            {
                Id = f.Id,
                Name = f.Name,
                NativeDataType = f.DataType,
                FrameworkDataType = f.FrameworkDataType,
                IsNullable = f.IsNullable,
                Ordinal = f.Ordinal,
                Description = f.Description,
                ClassificationId = f.ClassificationId,
                DatumTypeId = f.DatumTypeId,
                MaxLength = f.MaxLength,
                Precision = f.Precision,
                Scale = f.Scale,
            }).ToList(),
            SurrogateKeyFields = KeyFieldNames(container, "Surrogate"),
            NaturalKeyFields = KeyFieldNames(container, "Natural"),
        };
        if (container.TypeId is not null)
            dto.ContainerType = container.TypeId;

        return dto;
    }

    /// <summary>Builds the container's keys, resolving each key field by name and each Foreign reference by the id of the key it cites.</summary>
    /// <remarks>
    /// A key field is cited by name because the caller cannot know a field's Id before this same request creates it. A key carries the id the caller chose, and a Foreign
    /// key cites the key it references by that id and by nothing else (FDW-9984).
    /// </remarks>
    [ReturnsResultCodeRange(21001, 21002)]
    [ReturnsResultCodes(21472, 91010)]
    [ReturnsResultCodeRange(31005, 31007)]
    protected internal Result<List<DataContainerKeyConfiguration>> BuildKeys(
        AddDataStoreContainerRequest request, DataContainerConfiguration container, IDataStoreImplementationConfiguration store)
    {
        return DataStoreContainerBuilder.Keys(
            request.Name, request.Keys, container, store.Paths.SelectMany(p => p.Containers.Select(c => new ReferenceableContainer(p.Name, c))), Logger);
    }

    /// <summary>Gets the names of the fields participating in the container's keys of the given type.</summary>
    /// <summary>Protected, not private: exercised directly by tests without the provider dependency.</summary>
    protected static List<string> KeyFieldNames(DataContainerConfiguration container, string keyTypeId) =>
        container.Keys
            .Where(k => string.Equals(k.TypeId, keyTypeId, StringComparison.OrdinalIgnoreCase))
            .SelectMany(k => k.KeyFields)
            .Select(kf => container.Fields.FirstOrDefault(f => f.Id == kf.DataContainerFieldId)?.Name)
            .Where(name => name is not null)
            .Select(name => name!)
            .ToList();
}
