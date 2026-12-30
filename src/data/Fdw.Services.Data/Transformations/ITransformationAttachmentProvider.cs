using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Transformations.Configuration;
using Fdw.Results;
using Fdw.Services.Configuration;

namespace Fdw.Services.Data.Transformations;

/// <summary>
/// What another domain asks the Transformation domain about the attachments of transformations to its field mappings
/// (<c>transform.FieldMappingTransformation</c>), in its own unit of work (FDW-8006).
/// </summary>
/// <remarks>
/// Why it is not a member of <see cref="ITransformationConfigurationProvider"/>: that interface's package describes transformations and does not
/// reference the configuration write path, whose unit this member takes.
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface ITransformationAttachmentProvider
{
    /// <summary>
    /// Closes, marked deleted as a detach writes them, the current attachments of transformations to field mappings that the write running in
    /// <paramref name="unit"/> removes.
    /// </summary>
    /// <param name="fieldMappingIds">The durable Ids of the removed field mappings.</param>
    /// <param name="unit">The unit of the write that removes them: the attachments close with it or not at all.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>
    /// Success; otherwise the failure that stops the write. A store whose schema does not declare the attachments is refused with a coded
    /// message (SERVICES-61096, or SERVICES-61100 for the schema): that there is nothing to close is never assumed.
    /// </returns>
    Task<Result> Detach(IReadOnlyCollection<Guid> fieldMappingIds, ConfigurationWriteScope unit, CancellationToken cancellationToken = default);
}
