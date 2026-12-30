using System.Collections.Generic;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Data.MsSql;

/// <summary>
/// A SQL Server stored procedure container: the concrete <see cref="DataContainer"/> base specialised for the
/// MsSql transport that states one operation. Its physical address is a <see cref="DatabasePath"/>;
/// its container type is <c>StoredProcedure</c>; its <see cref="DataContainer.Schema"/> projects the
/// <see cref="IMsSqlDataField"/> child nodes (which implement <see cref="IField"/>).
/// </summary>
/// <remarks>
/// Why: the container a StoredProcedure store entry builds (FDW-6682), modelled on the view container. A built container is
/// complete — fields, keys, and referencing keys are supplied at construction and there is no
/// materialization step. A procedure is executed and nothing else, so the only supported operation is Execute.
/// </remarks>
public sealed class MsSqlStoredProcedureContainer : DataContainer
{
    // The StoredProcedure option states the operations this container supports; the container does not choose them (FDW-6309).
    private static readonly StoredProcedureContainerType ContainerOption = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="MsSqlStoredProcedureContainer"/> class.
    /// </summary>
    /// <param name="name">The procedure name.</param>
    /// <param name="description">Optional human-readable description.</param>
    /// <param name="parent">The tree-navigation parent path that owns this container.</param>
    /// <param name="fields">The SQL Server field child nodes (also projected to the schema).</param>
    /// <param name="keys">The keys defined on this container.</param>
    /// <param name="referencingKeys">The inbound FK references to this container.</param>
    /// <param name="physicalPath">The physical SQL Server address read by the translators.</param>
    /// <param name="format">The serialization format.</param>
    /// <param name="metadata">Container metadata.</param>
    /// <param name="logger">Logger for navigation diagnostics. Defaults to a null logger.</param>
    public MsSqlStoredProcedureContainer(
        string name,
        string? description,
        IDataNodePath parent,
        IReadOnlyList<IMsSqlDataField> fields,
        IReadOnlyList<IContainerKey> keys,
        Result<IReadOnlyList<ReferencingKeyBinding>> referencingKeys,
        DatabasePath physicalPath,
        IFormatType format,
        IReadOnlyDictionary<string, object> metadata,
        ILogger<MsSqlStoredProcedureContainer>? logger = null)
        : base(
            name,
            description,
            parent,
            fields,
            keys,
            referencingKeys,
            ContainerOption,
            format,
            physicalPath,
            [.. ContainerOption.SupportedOperations],
            metadata,
            logger)
    {
    }
}
