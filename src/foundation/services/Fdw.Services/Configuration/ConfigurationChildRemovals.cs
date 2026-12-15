using System;
using System.Collections.Generic;
using System.Linq;

namespace Fdw.Services.Configuration;

/// <summary>
/// What one write of a member retired and wrote of the child types its provider observes (<see cref="IConfigurationChildRemovalObserver{TImplementationConfiguration}"/>):
/// the children removed are those retired and not written again.
/// </summary>
internal sealed class ConfigurationChildRemovals
{
    private readonly Dictionary<Type, HashSet<Guid>> _retired;
    private readonly Dictionary<Type, HashSet<Guid>> _written;

    /// <summary>Starts a record of one write.</summary>
    /// <param name="observed">The child types to record.</param>
    public ConfigurationChildRemovals(IReadOnlyCollection<Type> observed)
    {
        _retired = observed.Distinct().ToDictionary(type => type, _ => new HashSet<Guid>());
        _written = observed.Distinct().ToDictionary(type => type, _ => new HashSet<Guid>());
    }

    /// <summary>Whether the provider asked to hear of this child type.</summary>
    /// <param name="childType">The child's configuration type.</param>
    /// <returns>True for an observed type.</returns>
    public bool Observes(Type childType) => _retired.ContainsKey(childType);

    /// <summary>Records a child the write retired; a type that is not observed is not recorded.</summary>
    /// <param name="childType">The child's configuration type.</param>
    /// <param name="childId">The child's durable Id.</param>
    public void Retired(Type childType, Guid childId)
    {
        if (_retired.TryGetValue(childType, out var ids)) ids.Add(childId);
    }

    /// <summary>Records a child the write wrote; a type that is not observed is not recorded.</summary>
    /// <param name="childType">The child's configuration type.</param>
    /// <param name="childId">The child's durable Id.</param>
    public void Wrote(Type childType, Guid childId)
    {
        if (_written.TryGetValue(childType, out var ids)) ids.Add(childId);
    }

    /// <summary>The children removed, by type: retired and not written again. A type that lost none is left out.</summary>
    /// <returns>Each observed type with the Ids it lost.</returns>
    public IReadOnlyList<(Type ChildType, IReadOnlyCollection<Guid> ChildIds)> Removed() =>
        [.. _retired
            .Select(pair => (ChildType: pair.Key, ChildIds: (IReadOnlyCollection<Guid>)[.. pair.Value.Where(id => !_written[pair.Key].Contains(id))]))
            .Where(removed => removed.ChildIds.Count > 0)];
}
