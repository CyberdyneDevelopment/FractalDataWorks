using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Context;
using Fdw.Services.Authentication.Abstractions.Execution;
using Fdw.Services.Authentication.Abstractions.Recheck;
using Fdw.Services.Authentication.Abstractions.SignIns;
using Fdw.Services.Authentication.Abstractions.Steps;
using Fdw.Services.Authentication.Flow;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Results;
using Fdw.Services.TokenManagers.Abstractions;

namespace Fdw.Services.Authentication.Tests.Flow;

/// <summary>A step that does whatever the test tells it to, including things it should not.</summary>
internal sealed class HostileStep : IAuthenticationStep
{
    public string Name { get; init; } = "Hostile";

    public IReadOnlyList<IContextElement> Requires { get; init; } = [];

    public IReadOnlyList<IContextElement> Contributes { get; init; } = [];

    public IReadOnlyList<string> AuthenticationMethods { get; init; } = [];

    public Func<AuthenticationContext, StepOutcome> Behaviour { get; init; } = _ => new StepOutcome.NotApplicable("nothing configured");

    public Task<IGenericResult<StepOutcome>> Execute(
        AuthenticationContext context, ITenantProvider tenants, ITenantAccess access, CancellationToken cancellationToken = default)
        => Task.FromResult(GenericResult<StepOutcome>.Success(Behaviour(context)));
}

/// <summary>
/// The steps a test's flow can name. In production the collection answers this — an option joined
/// it by being referenced — but the runner's invariants are about what it does with a step's own
/// declarations, so proving them needs steps that differ per case.
/// </summary>
internal sealed class NamedSteps
{
    private readonly Dictionary<string, IAuthenticationStep> _steps = new(StringComparer.Ordinal);

    public NamedSteps Add(string name, IAuthenticationStep step)
    {
        _steps[name] = step;
        return this;
    }

    /// <summary>Reads as the runner reads the collection: a name in, a step or nothing out.</summary>
    public IAuthenticationStep? Lookup(string stepName)
        => _steps.TryGetValue(stepName, out var s) ? s : null;
}

/// <summary>Builds a flow's step list from names, each carrying no settings.</summary>
internal static class FlowSteps
{
    public static IReadOnlyList<AuthenticationFlowStep> Named(params string[] names)
        => [.. Array.ConvertAll(names, n => new AuthenticationFlowStep { Name = n, Configuration = null })];
}

/// <summary>Counts methods. Two or more is "strong", one is "weak", none is null.</summary>
internal sealed class CountingAcrPolicy : IAcrPolicy
{
    public string? Evaluate(IReadOnlyList<string> achievedMethods) => achievedMethods.Count switch
    {
        0 => null,
        1 => "weak",
        _ => "strong",
    };

    public IGenericResult<bool> Meets(string? achieved, string? required)
        => GenericResult<bool>.Success(required is null
            || (required == "weak" && achieved is "weak" or "strong")
            || (required == "strong" && achieved == "strong"));
}

/// <summary>The assurance levels these tests declare, as a deployment's package would: one factor kind, and two.</summary>
internal static class TestAssuranceLevels
{
    public static readonly IAssuranceLevel SingleFactor = new TestSingleFactorLevel();

    public static readonly IAssuranceLevel MultiFactor = new TestMultiFactorLevel();

    public static readonly IReadOnlyCollection<IAssuranceLevel> All = [SingleFactor, MultiFactor];

    public static StandardAcrPolicy Policy() => new(All, null);
}

/// <summary>One kind of factor.</summary>
internal sealed class TestSingleFactorLevel()
    : AssuranceLevelBase("SingleFactor", "urn:test:acr:single-factor", 1, "Declared by the authentication tests.");

/// <summary>Two distinct kinds of factor.</summary>
internal sealed class TestMultiFactorLevel()
    : AssuranceLevelBase("MultiFactor", "urn:test:acr:multi-factor", 2, "Declared by the authentication tests.");

/// <summary>Records what it was asked to mint, so a test can inspect it.</summary>
internal sealed class RecordingIssuer : ITokenIssuer
{
    public IssuanceRequest? LastRequest { get; private set; }

    public int IssueCount { get; private set; }

    public Task<IGenericResult<IssuedToken>> Issue(IssuanceRequest request, CancellationToken cancellationToken = default)
    {
        LastRequest = request;
        IssueCount++;
        return Task.FromResult(GenericResult<IssuedToken>.Success(new IssuedToken
        {
            AccessToken = "test-token",
            TokenType = "Bearer",
            ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(15),
        }));
    }
}

/// <summary>Answers <see cref="Get"/> with the one flow it was built from, by name.</summary>
internal sealed class StaticFlowProvider : IAuthenticationFlowProvider
{
    private readonly AuthenticationFlow _flow;

    public StaticFlowProvider(AuthenticationFlow flow) => _flow = flow;

    public Task<IGenericResult<AuthenticationFlow>> Get(string flowName, CancellationToken cancellationToken = default)
        => Task.FromResult(string.Equals(flowName, _flow.Name, StringComparison.Ordinal)
            ? GenericResult<AuthenticationFlow>.Success(_flow)
            : GenericResult<AuthenticationFlow>.Failure(ServicesResultCodes.ByName("ConfigurationNotFound")));

    public Task<IGenericResult<IReadOnlyList<AuthenticationFlow>>> Get(CancellationToken cancellationToken = default)
        => Task.FromResult(GenericResult<IReadOnlyList<AuthenticationFlow>>.Success([_flow]));

    public Task<IGenericResult> LoadAndValidate(CancellationToken cancellationToken = default)
        => Task.FromResult<IGenericResult>(GenericResult.Success());
}

/// <summary>Single-use by TryRemove, so consuming is atomic rather than check-then-act.</summary>
internal sealed class InMemoryExecutions : IAuthenticationExecutionStore
{
    private readonly ConcurrentDictionary<string, ExecutionRecord> _records = new(StringComparer.Ordinal);
    private int _next;

    public Task<IGenericResult<string>> Suspend(ExecutionRecord record, CancellationToken cancellationToken = default)
    {
        var token = $"resume-{Interlocked.Increment(ref _next)}";
        _records[token] = record;
        return Task.FromResult(GenericResult<string>.Success(token));
    }

    public Task<IGenericResult<ExecutionRecord>> TryConsume(string resumeToken, CancellationToken cancellationToken = default)
        => Task.FromResult(_records.TryRemove(resumeToken, out var r)
            ? GenericResult<ExecutionRecord>.Success(r)
            : GenericResult<ExecutionRecord>.Failure(ServicesResultCodes.ByName("ConfigurationNotFound")));
}

/// <summary>
/// The comparison with ended sign-ins, for tests that are about something else: it finds nothing ended, whatever moment it is given.
/// The comparison itself is proved with the real store in SignInOvertaken.feature (FDW-8503).
/// </summary>
internal sealed class NothingEndedRecheck : IAccessRecheck
{
    public Task<IGenericResult> Confirm(Guid userId, DateTimeOffset? accessReadAt, CancellationToken cancellationToken = default)
        => Task.FromResult(GenericResult.Success());
}

/// <summary>
/// Records the sign-ins the runner reports. A log whose row cannot be written (<see cref="Fails"/>) says so in its own line and answers its caller nothing
/// (FDW-9639), as the real log does, so a failing log records the attempt here and the caller goes on.
/// </summary>
internal sealed class RecordingSignIns : ISignInLog
{
    public List<(Guid UserId, string? ServiceName, string FlowName, DateTimeOffset At)> Recorded { get; } = [];

    public bool Fails { get; init; }

    public Task Record(SignInEntry entry, CancellationToken cancellationToken = default)
    {
        Recorded.Add((entry.UserId, entry.ServiceName, entry.FlowName, entry.At));
        return Task.CompletedTask;
    }

    // The runner reads who is calling for the sign-in it records; a flow run in a test has no request.
    public SignInCaller Caller() => SignInCaller.NotKnown;

    // The runner only records; reading the log is not part of a flow.
    public Task<IGenericResult<IReadOnlyDictionary<Guid, DateTimeOffset>>> LastSignIns(IReadOnlyList<Guid> userIds, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("a flow does not read the sign-in log");

    public Task<IGenericResult<IReadOnlyList<SignInRecord>>> SignIns(Guid userId, int skip, int take, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("a flow does not read the sign-in log");
}
