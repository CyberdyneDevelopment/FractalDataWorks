using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Results;

namespace Fdw.Services.Configuration;

/// <summary>Puts members of domains in apps, takes them out, and reads which are in which (FDW-10000).</summary>
/// <remarks>
/// The service base cannot reference the apps domain, so a provider asks through this and the apps package answers. Each call acts for the tenant the caller acts in. It does not
/// ask who may change the member: whoever calls has read the member as the caller and decided that.
/// </remarks>
public interface IConfigurationAppLinks
{
    /// <summary>Puts a member in an app. A member that is in it already is left as it is.</summary>
    /// <param name="request">The member.</param>
    /// <param name="app">The app's name or slug.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success; or the refusal, when there is no such app or the caller's tenant does not have it, and nothing is written.</returns>
    /// <remarks>
    /// Only the tenant is asked. A member can be put in an app the caller's own organization took away: that hides the app from the organization's people and changes nothing
    /// the tenant holds.
    /// </remarks>
    Task<IGenericResult> Attach(AppLinkRequest request, string app, CancellationToken cancellationToken = default);

    /// <summary>Puts a member in an app in the unit that makes the member.</summary>
    /// <param name="request">The member.</param>
    /// <param name="app">The app's name or slug.</param>
    /// <param name="unit">The unit of work that makes the member; the link is written into it.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success; or the refusal, when there is no such app or the caller's tenant does not have it, which stops the member being made.</returns>
    Task<IGenericResult> Attach(AppLinkRequest request, string app, ConfigurationWriteScope unit, CancellationToken cancellationToken = default);

    /// <summary>Takes a member out of an app. A member that is not in it is left as it is.</summary>
    /// <param name="request">The member.</param>
    /// <param name="app">The app's name or slug.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success; or the refusal when there is no such app.</returns>
    Task<IGenericResult> Detach(AppLinkRequest request, string app, CancellationToken cancellationToken = default);

    /// <summary>Lists the apps a member is in, in name order. An app that was deleted is not listed.</summary>
    /// <param name="request">The member.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The apps, none when the member is in no app; otherwise why they could not be read.</returns>
    Task<IGenericResult<IReadOnlyList<AppLink>>> AppsOf(AppLinkRequest request, CancellationToken cancellationToken = default);

    /// <summary>Lists the durable ids of the members of one kind that are in an app.</summary>
    /// <param name="kind">What the members are.</param>
    /// <param name="app">The app's name or slug.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The ids, none when the app holds no member of the kind; otherwise the refusal when there is no such app, or why they could not be read.</returns>
    Task<IGenericResult<IReadOnlyList<Guid>>> MembersOf(string kind, string app, CancellationToken cancellationToken = default);

    /// <summary>What narrows a domain's list to the members that are in an app (FDW-9999): one condition of the list's own query, so the store searches, pages and counts the narrowed list.</summary>
    /// <param name="kind">What the members are.</param>
    /// <param name="app">The app's name or slug.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The condition, which <see cref="MemberScope.Within"/> adds to a query; otherwise the refusal when there is no such app or the caller acts in no tenant.</returns>
    Task<IGenericResult<IFilterNode>> InApp(string kind, string app, CancellationToken cancellationToken = default);

    /// <summary>Takes a member that is being deleted out of every app, in the unit that deletes it.</summary>
    /// <param name="request">The member being deleted.</param>
    /// <param name="unit">The unit of work that deletes the member; the release writes into it.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success, also when the member is in no app; otherwise the failure that stops the delete.</returns>
    Task<IGenericResult> Release(AppLinkRequest request, ConfigurationWriteScope unit, CancellationToken cancellationToken = default);
}
