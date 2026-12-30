using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Abstractions.Creation;

/// <summary>Makes one part of a new thing in the domain that owns the part: an organization's default workspace, a tenant's first administrator.</summary>
/// <typeparam name="TRequest">The request the part belongs to.</typeparam>
/// <remarks>
/// The domain that creates the thing does not know the domain that makes the part. The owner of the part registers one of these, and the creation finds it by
/// <see cref="Part"/>, so a host has the parts of the packages it references and no stand-in for the others.
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface ICreatedWith<in TRequest>
    where TRequest : ICreationRequest
{
    /// <summary>Returns the name of the part, as a request's <see cref="ICreationRequest.Parts"/> names it.</summary>
    string Part { get; }

    /// <summary>Returns where the part comes among the parts of one thing, lowest first.</summary>
    int Order { get; }

    /// <summary>Says whether the part can be made, before anything is written.</summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>Success, or the refusal of the whole request.</returns>
    Task<Result> Check(TRequest request, CancellationToken cancellationToken = default);

    /// <summary>Makes the part.</summary>
    /// <param name="request">The request.</param>
    /// <param name="createdId">The id of the thing the part belongs to, whose own record is written.</param>
    /// <param name="cancellationToken">Not the caller's token: once the first row is written the creation is finished or undone.</param>
    /// <returns>Success, or the failure that ends the creation. A part that fails is removed too, so it may leave something half made.</returns>
    Task<Result> Make(TRequest request, Guid createdId, CancellationToken cancellationToken = default);

    /// <summary>Removes the part, when it or a later one failed.</summary>
    /// <param name="request">The request.</param>
    /// <param name="createdId">The id of the thing the part belongs to.</param>
    /// <param name="cancellationToken">Not the caller's token.</param>
    /// <returns>Success, also when there was nothing to remove; or the failure that left something behind.</returns>
    Task<Result> Remove(TRequest request, Guid createdId, CancellationToken cancellationToken = default);
}
