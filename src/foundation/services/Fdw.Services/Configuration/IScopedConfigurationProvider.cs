using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;

namespace Fdw.Services.Configuration;

/// <summary>A domain's provider limited to one scope: every read and every write stays inside it (FDW-10410).</summary>
/// <typeparam name="TImplementationConfiguration">The domain's implementation contract.</typeparam>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IScopedConfigurationProvider<TImplementationConfiguration>
    where TImplementationConfiguration : IImplementationConfiguration
{
    /// <summary>Gets the scope the provider is limited to.</summary>
    ConfigurationScopeBase Scope { get; }

    /// <summary>Gets the member with a name, or with a slug where the domain has slugs.</summary>
    /// <param name="nameOrSlug">The name or slug.</param>
    /// <param name="levels">How many levels of child collections to read; see <see cref="ConfigurationLevels"/>.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The member; null when none in the scope has the name; a failure when more than one has.</returns>
    Task<Result<TImplementationConfiguration>> Get(string nameOrSlug, int levels, CancellationToken cancellationToken = default);

    /// <summary>Gets the member with an id.</summary>
    /// <param name="id">The member's durable id.</param>
    /// <param name="levels">How many levels of child collections to read; see <see cref="ConfigurationLevels"/>.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The member; null when it is not in the scope.</returns>
    Task<Result<TImplementationConfiguration>> Get(Guid id, int levels, CancellationToken cancellationToken = default);

    /// <summary>Gets one page of the scope's members.</summary>
    /// <param name="query">Which of them, in what order, which page, and whether a total is wanted. The total counts the scope's members only.</param>
    /// <param name="levels">How many levels of child collections to read; see <see cref="ConfigurationLevels"/>.</param>
    /// <param name="options">What the read does beyond its rows.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The page.</returns>
    Task<Result<ConfigurationPage<TImplementationConfiguration>>> Get(
        DomainQuery query, int levels, ConfigurationReadOptions options, CancellationToken cancellationToken = default);

    /// <summary>Makes a member in the scope.</summary>
    /// <param name="record">The member.</param>
    /// <param name="domain">The domain.</param>
    /// <param name="implementationName">The implementation.</param>
    /// <param name="name">The member's name.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success, or why nothing was made.</returns>
    Task<Result> Create(
        TImplementationConfiguration record, string domain, string implementationName, string name, CancellationToken cancellationToken = default);

    /// <summary>Makes a member in the scope, or changes the one with its name or id.</summary>
    /// <param name="record">The member.</param>
    /// <param name="domain">The domain.</param>
    /// <param name="implementationName">The implementation.</param>
    /// <param name="name">The member's name.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success, or why nothing was saved. A member outside the scope is not changed.</returns>
    Task<Result> Save(
        TImplementationConfiguration record, string domain, string implementationName, string name, CancellationToken cancellationToken = default);

    /// <summary>Changes a member of the scope.</summary>
    /// <param name="record">The member.</param>
    /// <param name="domain">The domain.</param>
    /// <param name="implementationName">The implementation.</param>
    /// <param name="name">The member's name.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success, or why nothing was changed. A change that takes the member out of the scope is refused.</returns>
    Task<Result> Update(
        TImplementationConfiguration record, string domain, string implementationName, string name, CancellationToken cancellationToken = default);

    /// <summary>Deletes a member of the scope by its id.</summary>
    /// <param name="id">The member's durable id.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success, or why nothing was deleted.</returns>
    Task<Result> Delete(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Deletes a member of the scope by its name, or by its slug where the domain has slugs.</summary>
    /// <param name="nameOrSlug">The name or slug.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success, or why nothing was deleted.</returns>
    Task<Result> Delete(string nameOrSlug, CancellationToken cancellationToken = default);
}
