using System;
using System.Linq;
using Fdw.Services.Connections;
using Fdw.Services.Data.Abstractions;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// A data store's detail as a route answers it: the store and its list of paths, shallow (no containers or fields). Shared by the read and the connect
/// routes (FDW-8723), so both answer a store the same way.
/// </summary>
public static class DataStoreDetailMapping
{
    /// <summary>Maps a data store configuration to its detail.</summary>
    /// <param name="config">The store.</param>
    /// <param name="mapPath">Maps one of its paths.</param>
    /// <returns>The detail, with no connection name: a route that may show it sets it.</returns>
    public static DataStoreDetailResponse Of(IDataStoreImplementationConfiguration config, Func<DataPathConfiguration, DataStorePathResponse> mapPath)
    {
        return new DataStoreDetailResponse
        {
            Id = config.Id,
            Name = config.Name,
            IsActive = config.IsActive,
            StoreType = config.Implementation,
            ConnectionId = config.ConnectionId,
            IsAbstract = DataStoreTypes.ByName(config.Implementation).IsAbstract,
            Description = config.Description,
            ClassificationId = config.ClassificationId,
            ShowInLineage = config.ShowInLineage,
            WriteMode = config.WriteMode,
            Paths = (config.Paths ?? []).Select(mapPath).ToList(),
            WorkingPaths = DataStoreWorkingPaths.Of(config),
            LastDiscoveredAt = config.LastDiscoveredAt,
            CreatedAt = config.CreatedAt,
            ModifiedAt = config.ModifyDate,
            CreatedBy = config.CreateBy,
            ModifiedBy = config.ModifyBy,
            CreatedOnBehalfOf = config.CreateOnBehalfOf,
            ModifiedOnBehalfOf = config.ModifyOnBehalfOf
        };
    }

    /// <summary>
    /// Maps a path to its DTO, shallow: a path's containers are fetched separately (GetDataStorePathsEndpointBase) only when that store's Containers view
    /// is opened, and a container's fields only when that container is.
    /// </summary>
    /// <param name="path">The path.</param>
    /// <returns>The path's DTO, with no containers.</returns>
    public static DataStorePathResponse Path(DataPathConfiguration path)
    {
        return new DataStorePathResponse
        {
            Id = path.Id,
            Name = path.Name,
            PathType = path.PathType ?? string.Empty,
            PathValue = path.PathValue,
            Description = path.Description,
            ClassificationId = path.ClassificationId,
            SourceDescription = path.SourceDescription,
            Containers = []
        };
    }
}
