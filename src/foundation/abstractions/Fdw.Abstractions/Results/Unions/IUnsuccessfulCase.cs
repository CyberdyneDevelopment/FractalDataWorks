using Fdw.Messages;
using Fdw.Results.Abstractions;

namespace Fdw.Results;

/// <summary>What <see cref="Failure"/> and <see cref="Cancelled"/> both answer, which <see cref="Unsuccessful"/> reads from the case it holds (FDW-8436).</summary>
internal interface IUnsuccessfulCase : IValueResultCase
{

    /// <summary>Gets the number <c>ResultTypes.ByCode</c> takes.</summary>
    int? Number { get; }

    /// <summary>Gets the failure or cancel below this one, or <see langword="null"/> when there is none.</summary>
    Unsuccessful? Cause { get; }

    /// <summary>Puts a code in front of a failure. A cancel stays a cancel, with the code's text added.</summary>
    /// <param name="code">The outer code.</param>
    /// <param name="details">Optional details.</param>
    /// <returns>The outer failure, or the cancel; the failure the refused number gives.</returns>
    Unsuccessful Chain(IResultCode code, IResultDetails? details);

    /// <summary>Keeps the case whole and adds the caller's message after its own.</summary>
    /// <param name="context">The caller's message.</param>
    /// <returns>The same case with the message last.</returns>
    Unsuccessful Caused(IGenericMessage context);

    /// <summary>Keeps the case whole and adds details.</summary>
    /// <param name="details">The details to add.</param>
    /// <returns>The same case with the details added.</returns>
    Unsuccessful WithDetails(IResultDetails details);

    /// <summary>Gives this case as a result with no value.</summary>
    /// <returns>The result that holds it.</returns>
    Result ToResult();
}
