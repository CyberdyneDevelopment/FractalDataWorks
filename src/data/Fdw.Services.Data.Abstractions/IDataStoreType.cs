using Fdw.Configuration;
using System;
using System.Collections.Generic;
using Fdw.Collections;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Abstractions;

/// <summary>
/// Interface for data store type definitions.
/// DataStore types define how to configure, create, and register data stores.
/// </summary>
public interface IDataStoreType : ITypeOption<Guid, IDataStoreType>
{

    /// <summary>
    /// Gets the configuration type for this data store type.
    /// </summary>
    Type ConfigurationType { get; }

    /// <summary>
    /// Supplies the per-transport <see cref="IDataStoreBuilder"/> that assembles this transport's
    /// <see cref="IDataStore"/> tree (store → paths → containers → fields → keys).
    /// </summary>
    /// <param name="logger">Logger for build diagnostics.</param>
    /// <returns>A fresh builder instance for one store build.</returns>
    /// <remarks>
    /// Why: replaces the never-called per-container <c>Build(...)</c> and the three duplicate tree
    /// builders. The MsSql option supplies an <c>MsSqlDataStoreBuilder</c>; non-SQL transports supply
    /// the generic builder. Each call returns a fresh builder (builders are single-use, stateful
    /// across <c>Configure</c>/<c>Add</c>/<c>Build</c>).
    /// </remarks>
    IDataStoreBuilder SupplyBuilder(ILogger? logger = null);

    /// <summary>
    /// Gets a value indicating whether this store type finds a container as a file, by the container's name plus its
    /// format's own extension (a FileSystem store).
    /// </summary>
    /// <remarks>
    /// A container of such a store must not be named with the extension: the store adds it, so a container named
    /// <c>people.xlsx</c> is looked up as <c>people.xlsx.xlsx</c> and never found. Declared on the option, like
    /// <c>WritesBinary</c> on a record writer type, so no caller matches on a store type's name.
    /// </remarks>
    bool AddressesContainersAsFiles { get; }

    /// <summary>
    /// Gets the rules for how a container of this store type pages its rows, or <see langword="null"/> when its containers do not page (FDW-5562).
    /// </summary>
    /// <remarks>
    /// A container that states paging in a store whose type has none is refused. Declared on the option, so no endpoint names a connection type.
    /// </remarks>
    IContainerPagingRules? ContainerPaging { get; }

    /// <summary>
    /// Gets the names of the container types (the options of <c>ContainerTypes</c>) a store of this type holds: the ones its builder builds (FDW-6428).
    /// </summary>
    /// <remarks>
    /// Stated by every data store type, never assumed. A container written to a store of this type, or built into one, is of one of these; one that states another
    /// connection type's option (a Table in an Http store) is refused at the write by <c>DataContainerTypeRule</c>, the rule the builder asks too.
    /// </remarks>
    IReadOnlyList<string> ContainerTypeNames { get; }

    /// <summary>Gets whether a store of this type is abstract: planned with its paths, containers and fields and no connection (FDW-8723).</summary>
    /// <remarks>
    /// Declared on the option, so no caller matches on a store type's name. A store of an abstract type has no connection: the validator refuses one, and
    /// every read or write of it is refused by name (<c>DataStoreNotConnected</c>). Every other type requires one.
    /// </remarks>
    bool IsAbstract { get; }

}

/// <summary>
/// Generic interface for data store types with typed configuration.
/// </summary>
/// <typeparam name="TConfiguration">The configuration type.</typeparam>
public interface IDataStoreType<TConfiguration> : IDataStoreType
    where TConfiguration : IGenericConfiguration
{
}
