using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Types;

/// <summary>
/// Provider for reading and writing TypeCollection metadata to a database.
/// </summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface ITypesProvider
{
    /// <summary>
    /// Gets all TypeCollection metadata.
    /// </summary>
    Task<Result<IReadOnlyList<TypeCollectionMetadata>>> GetCollections(CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets a TypeCollection by name.
    /// </summary>
    Task<Result<TypeCollectionMetadata>> GetCollection(string name, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets all TypeOptions for a collection.
    /// </summary>
    Task<Result<IReadOnlyList<TypeOptionMetadata>>> GetOptions(int collectionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Persists TypeCollection metadata.
    /// </summary>
    Task<Result> SaveCollection(TypeCollectionMetadata collection, CancellationToken cancellationToken = default);

    /// <summary>
    /// Persists TypeOption metadata.
    /// </summary>
    Task<Result> SaveOption(TypeOptionMetadata option, CancellationToken cancellationToken = default);
}
