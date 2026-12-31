using Fdw.Messages;
using Fdw.Results.Abstractions;

namespace Fdw.Results;

/// <summary>
/// What a caller adds when it hands a failure to <see cref="IResultType.Process{T}"/> (FDW-5475).
/// </summary>
/// <remarks>
/// Why arguments and not option state: an option is one shared object for the whole process, so everything that belongs to one call
/// comes in with the call. A caller that has nothing to add passes <c>new ResultContext()</c>.
/// </remarks>
public sealed class ResultContext
{
    /// <summary>Initializes a new instance of the <see cref="ResultContext"/> class.</summary>
    /// <param name="message">The caller's own message, which says where the failure surfaced; <see langword="null"/> adds none.</param>
    /// <param name="details">The values the caller knows about the failure; <see langword="null"/> adds none.</param>
    public ResultContext(IGenericMessage? message = null, IResultDetails? details = null)
    {
        Message = message;
        Details = details;
    }

    /// <summary>Gets the caller's own message, added after the failure's messages; <see langword="null"/> when the caller adds none.</summary>
    public IGenericMessage? Message { get; }

    /// <summary>Gets the values the caller adds to the failure's details; <see langword="null"/> when the caller adds none.</summary>
    public IResultDetails? Details { get; }
}
