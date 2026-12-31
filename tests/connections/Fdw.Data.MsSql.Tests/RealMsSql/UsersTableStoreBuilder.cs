using System.Collections.Generic;
using System.Linq;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Schema;
using Fdw.Services.Connections;
using Fdw.Services.Data.Builders;
using Fdw.Services.Data.DataNodes;

namespace Fdw.Data.MsSql.Tests.RealMsSql;

/// <summary>
/// Builds a store of real SQL Server table containers, with the keys their configuration declares (FDW-8366). It makes each field and table
/// the way the reference SQL Server store builder does, whose package is not one this repository references.
/// </summary>
internal sealed class UsersTableStoreBuilder : DataStoreBuilderBase
{
    /// <inheritdoc/>
    protected override IDataField BuildField(DataContainerFieldConfiguration fieldCfg)
        => new MsSqlDataField(
            name: fieldCfg.Name,
            description: null,
            ordinal: fieldCfg.Ordinal,
            isNullable: fieldCfg.IsNullable,
            nativeType: (DataTypeOptionBase)MsSqlNativeTypeResolver.Resolve(fieldCfg.DataType),
            precision: null,
            scale: null,
            maxLength: null,
            collation: null,
            datumType: DatumTypes.ById(fieldCfg.DatumTypeId),
            isSystemProvided: fieldCfg.IsSystemProvided,
            hasDefault: fieldCfg.HasDefault);

    /// <inheritdoc/>
    protected override IDataContainer BuildContainer(
        DataContainerConfiguration containerCfg,
        IDataNodePath parent,
        IReadOnlyList<IDataField> fields,
        IReadOnlyList<IContainerKey> keys,
        Result<IReadOnlyList<ReferencingKeyBinding>> referencingKeys)
        => new MsSqlTableContainer(
            containerCfg.Name,
            null,
            parent,
            fields.OfType<IMsSqlDataField>().ToList(),
            keys,
            referencingKeys,
            new DatabasePath(null, PhysicalPathOf(parent), containerCfg.Name),
            FormatTypes.Tabular,
            ContainerComposition.BuildMetadata(containerCfg, FormatTypes.Tabular));
}
