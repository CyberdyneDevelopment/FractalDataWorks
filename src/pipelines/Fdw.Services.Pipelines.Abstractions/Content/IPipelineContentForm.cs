using Fdw.Configuration;
using Fdw.Results;

namespace Fdw.Services.Pipelines.Abstractions.Content;

/// <summary>Fingerprints the content of a pipeline or a transformation.</summary>
public interface IPipelineContentForm
{
    /// <summary>Gets the fingerprint of the content.</summary>
    /// <param name="configuration">The pipeline or transformation, read whole.</param>
    /// <returns>The SHA-256 of the content form, in lower-case hexadecimal.</returns>
    [ReturnsResultCodes(60870, 91010)]
    Result<string> Fingerprint(IImplementationConfiguration configuration);
}
