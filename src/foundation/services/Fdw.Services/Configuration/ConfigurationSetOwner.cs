using System;

namespace Fdw.Services.Configuration;

/// <summary>
/// One owner row of a set read: the record, the physical key its child rows hang from, and the durable Id of the domain row above it.
/// </summary>
/// <param name="Row">The detached record the children are set on.</param>
/// <param name="RowId">The owner row's physical key, as the store holds it; a child row's Foreign key holds this value.</param>
/// <param name="DomainId">
/// The durable Id of the domain row an implementation row hangs from, which a child collection owned by the domain row holds (FDW-9499); none for a
/// row further down the cascade, which has no domain row of its own.
/// </param>
internal sealed record ConfigurationSetOwner(object Row, long RowId, Guid? DomainId);
