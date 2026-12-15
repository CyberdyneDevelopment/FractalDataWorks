using Fdw.Documents.Records.Abstractions.Results;
using Fdw.Results;
using Fdw.Services.Abstractions;

namespace Fdw.Documents.Records.Tests.Scenarios;

/// <summary>
/// Stands in for the owning domains' providers behind <see cref="ICitedConfigurations"/> (FDW-8979): it states where a target stands and which tenant its row states, says
/// absent for one it was told nothing about, fails for a container it was told to, and keeps what it was asked. Reading as a caller who sees every tenant is the case it keeps:
/// a target of another tenant stands Current here, and only its stated tenant tells it apart.
/// </summary>
internal sealed class FakeCitedConfigurations : ICitedConfigurations
{
    private readonly Dictionary<(string Container, Guid Id), ICitedState> _states = [];
    private readonly Dictionary<(string Container, Guid Id), Guid> _tenants = [];
    private readonly HashSet<string> _failing = [];

    /// <summary>What was asked, in order.</summary>
    public List<(string Container, Guid Id)> Asked { get; } = [];

    /// <summary>States where a target stands.</summary>
    public void Stand(string container, Guid id, ICitedState state, Guid? tenant = null)
    {
        _states[(container, id)] = state;
        if (tenant is { } stated)
        {
            _tenants[(container, id)] = stated;
        }
    }

    /// <summary>States that every read of a container fails.</summary>
    public void Fail(string container) => _failing.Add(container);

    /// <inheritdoc />
    public Task<IGenericResult<ICitedState>> StateOf(Citation citation, Guid id, CancellationToken cancellationToken = default)
    {
        var container = citation.Container.ShouldNotBeNull();
        Asked.Add((container, id));
        if (_failing.Contains(container))
        {
            return Task.FromResult(GenericResult<ICitedState>.Failure(
                DocumentRecordResultCodes.ByName("DocumentRecordCommandRefused"), ResultDetails.Create("command", "StateOf", "reason", "the configuration database is unreadable")));
        }

        return Task.FromResult(GenericResult<ICitedState>.Success(_states.TryGetValue((container, id), out var state) ? state : CitedStates.Absent));
    }

    /// <inheritdoc />
    public Task<IGenericResult<Guid>> TenantOf(Citation citation, Guid id, CancellationToken cancellationToken = default)
    {
        var container = citation.Container.ShouldNotBeNull();
        if (_failing.Contains(container))
        {
            return Task.FromResult(GenericResult<Guid>.Failure(
                DocumentRecordResultCodes.ByName("DocumentRecordCommandRefused"), ResultDetails.Create("command", "TenantOf", "reason", "the configuration database is unreadable")));
        }

        return Task.FromResult(_tenants.TryGetValue((container, id), out var tenant)
            ? GenericResult<Guid>.Success(tenant)
            : GenericResult<Guid>.Failure(DocumentRecordResultCodes.ByName("DocumentLinkTargetNotChecked"), ResultDetails.Create("TargetKind", container, "Reason", "no tenant was stated")));
    }
}
