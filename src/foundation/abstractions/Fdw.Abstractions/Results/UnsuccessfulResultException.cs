using System;

namespace Fdw.Results;

/// <summary>
/// A failure or a cancel, raised where only an exception can reach the caller, such as a factory the container calls (FDW-10707).
/// </summary>
/// <remarks>A method that can return a result returns it; it never raises this.</remarks>
public sealed class UnsuccessfulResultException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="UnsuccessfulResultException"/> class.</summary>
    /// <param name="refusal">The failure or the cancel; its last message is the exception's message.</param>
    public UnsuccessfulResultException(Result refusal)
        : base(refusal.CurrentMessage ?? string.Empty)
    {
        Refusal = refusal;
    }

    /// <summary>Initializes a new instance of the <see cref="UnsuccessfulResultException"/> class.</summary>
    /// <param name="message">The message.</param>
    public UnsuccessfulResultException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="UnsuccessfulResultException"/> class.</summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The cause.</param>
    public UnsuccessfulResultException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="UnsuccessfulResultException"/> class.</summary>
    public UnsuccessfulResultException()
    {
    }

    /// <summary>Gets the failure or the cancel, or <see langword="null"/> when only a message was given.</summary>
    public Result? Refusal { get; }
}
