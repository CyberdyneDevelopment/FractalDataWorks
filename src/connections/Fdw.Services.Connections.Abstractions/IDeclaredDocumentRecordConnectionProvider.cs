using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Connections.Abstractions;

/// <summary>
/// Opens a connection the host declares in its <c>configurationSchema.json</c> as a DocumentRecord connection (FDW-10425).
/// </summary>
/// <remarks>
/// Only a connection the file lists under <c>ConnectionPurposes.DocumentRecords</c> is opened. Any other declared connection is refused, so a grant
/// reaches no other database of the host.
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IDeclaredDocumentRecordConnectionProvider
{
    /// <summary>Whether the host declares a connection of this name, for any purpose.</summary>
    /// <param name="connectionName">The connection's name.</param>
    /// <returns>True when the host's file declares it.</returns>
    bool Declares(string connectionName);

    /// <summary>Whether the host lists a connection of this name for document records (FDW-10801).</summary>
    /// <param name="connectionName">The connection's name.</param>
    /// <returns>True when the host's file lists it under <c>ConnectionPurposes.DocumentRecords</c>.</returns>
    bool ServesDocumentRecords(string connectionName);

    /// <summary>Opens the declared connection named <paramref name="connectionName"/> as a DocumentRecord connection.</summary>
    /// <param name="connectionName">The connection's name in <c>configurationSchema.json</c>.</param>
    /// <param name="cancellationToken">Cancels the open.</param>
    /// <returns>The connection, or why it was refused or could not be opened.</returns>
    Task<Result<IDocumentRecordConnection>> Get(string connectionName, CancellationToken cancellationToken = default);
}
