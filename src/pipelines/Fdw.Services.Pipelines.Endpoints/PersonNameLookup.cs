using System;
using System.Collections.Generic;
using Fdw.Services.Etl.Execution.Claims;
using Fdw.Services.Pipelines.Clients.Abstractions;
using Fdw.Services.Users;

namespace Fdw.Services.Pipelines.Endpoints;

/// <summary>The names one answer may show, read once (see <see cref="PersonNames"/>), and the one place a person's name and its state are put on an answer (FDW-8022).</summary>
internal sealed class PersonNameLookup
{
    private readonly bool _mayReadUsers;
    private readonly IReadOnlyDictionary<Guid, string> _names;

    /// <summary>Initializes a new instance of the <see cref="PersonNameLookup"/> class.</summary>
    /// <param name="mayReadUsers">Whether the caller passes the users read policy.</param>
    /// <param name="names">The account name of each person the caller is shown, by the person's id.</param>
    public PersonNameLookup(bool mayReadUsers, IReadOnlyDictionary<Guid, string> names)
    {
        _mayReadUsers = mayReadUsers;
        _names = names;
    }

    /// <summary>Gets a person's name and the state that says why there is none.</summary>
    /// <param name="personId">The person.</param>
    /// <returns>The name, or null with <c>NotPermitted</c> or <c>NotVisible</c>.</returns>
    public (string? Name, string State) Of(Guid personId)
    {
        if (!_mayReadUsers)
            return (null, PersonNameStates.ByName("NotPermitted").Name);

        return _names.TryGetValue(personId, out var name)
            ? (name, PersonNameStates.ByName("Shown").Name)
            : (null, PersonNameStates.ByName("NotVisible").Name);
    }

    /// <summary>Makes the answer's form of a standing hold, with who placed it.</summary>
    /// <param name="hold">The hold.</param>
    /// <returns>The hold as an answer carries it.</returns>
    public PipelineKeyHoldResponse Answer(PipelineKeyStandingHold hold)
    {
        var (name, state) = Of(hold.HeldBy);
        return new PipelineKeyHoldResponse { Key = hold.Key, HeldBy = hold.HeldBy, HeldByName = name, HeldByNameState = state, HeldAt = hold.HeldAt, Reason = hold.Reason };
    }
}
