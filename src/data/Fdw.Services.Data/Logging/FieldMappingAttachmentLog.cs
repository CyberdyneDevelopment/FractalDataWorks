using Fdw.MessageLogging;
using Fdw.Messages;
using Fdw.Services.Data.Transformations;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Logging;

/// <summary>MessageLogging for the attachments of transformations to field mappings that <see cref="TransformationConfigurationProvider"/> closes.</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("DATA")]
internal static partial class FieldMappingAttachmentLog<T>
{
    /// <summary>The attachments of field mappings a write removes are about to be closed (FDW-8006).</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="fieldMappingCount">How many field mappings were removed.</param>
    [MessageLogging(EventId = 11573, Level = LogLevel.Trace,
        Message = "Closing the transformation attachments of {fieldMappingCount} removed field mapping(s)")]
    internal static partial IGenericMessage Closing(ILogger<T> logger, int fieldMappingCount);
}
