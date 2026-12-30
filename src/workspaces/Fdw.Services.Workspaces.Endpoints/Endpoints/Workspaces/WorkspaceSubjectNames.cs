using System;
using System.Collections.Generic;
using Fdw.Services.Workspaces.Abstractions;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>The names of users and roles, by id.</summary>
/// <param name="users">The names of the users.</param>
/// <param name="roles">The names of the roles.</param>
internal sealed class WorkspaceSubjectNames(Dictionary<Guid, string> users, Dictionary<Guid, string> roles)
{
    /// <summary>Gets the name of a user.</summary>
    /// <param name="id">The user's id.</param>
    /// <returns>The name; null when the user is not found or has no name.</returns>
    public string? OfUser(Guid id) => users.GetValueOrDefault(id);

    /// <summary>Gets the name of a subject.</summary>
    /// <param name="subjectType">User or Role.</param>
    /// <param name="id">The subject's id.</param>
    /// <returns>The name; null when the subject is not found or has no name.</returns>
    public string? OfSubject(string subjectType, Guid id) => IsRole(subjectType) ? roles.GetValueOrDefault(id) : users.GetValueOrDefault(id);

    /// <summary>Tells whether a subject type is Role.</summary>
    /// <param name="subjectType">The subject type.</param>
    /// <returns>True for Role.</returns>
    public static bool IsRole(string subjectType) => ReferenceEquals(WorkspaceSubjectTypes.ByName(subjectType), WorkspaceSubjectTypes.Role);
}
