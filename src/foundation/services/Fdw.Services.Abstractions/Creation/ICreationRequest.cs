using System.Collections.Generic;

namespace Fdw.Services.Abstractions.Creation;

/// <summary>A request to create something, which says what is to be made with it.</summary>
public interface ICreationRequest
{
    /// <summary>Returns the names of the parts this request asks to have made with the thing: each is made by the one <see cref="ICreatedWith{TRequest}"/> of that name.</summary>
    /// <remarks>A part that is not named is not made. One that is named and that nothing in the host makes refuses the request before anything is written.</remarks>
    IReadOnlyList<string> Parts { get; }
}
