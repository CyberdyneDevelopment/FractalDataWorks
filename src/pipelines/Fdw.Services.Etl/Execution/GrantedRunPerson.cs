using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Logging;
using Fdw.Services.Pipelines.Abstractions.Runs;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// Says who a start that names a stored grant acts as: the person the grant names, judged by the judgment a schedule's fire gets (<see cref="RunGrantJudgment"/>). The grant is read
/// in the caller's tenant, so a host that starts a person's run elevates to the system with the run's tenant before it starts it.
/// </summary>
public sealed class GrantedRunPerson : IGrantedRunPerson
{
    private readonly IRunGrants _grants;
    private readonly IServiceProvider _services;
    private readonly TimeProvider _time;
    private readonly ILogger<GrantedRunPerson> _logger;

    /// <summary>Initializes a new instance of the <see cref="GrantedRunPerson"/> class.</summary>
    /// <param name="grants">Reads the grant.</param>
    /// <param name="services">The services the person is judged with: the eligibility check, the tenant provider, the person's permissions and the role grants.</param>
    /// <param name="time">The clock the grant's end is judged against.</param>
    /// <param name="logger">The logger.</param>
    public GrantedRunPerson(IRunGrants grants, IServiceProvider services, TimeProvider time, ILogger<GrantedRunPerson>? logger = null)
    {
        _grants = grants;
        _services = services;
        _time = time;
        _logger = logger ?? NullLogger<GrantedRunPerson>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<Guid>> Judge(GrantedRunStart start, CancellationToken cancellationToken = default)
    {
        var refusals = new RunGrantRefusals(
            reason => GrantedRunLog<GrantedRunPerson>.GrantNotRead(_logger, start.GrantId, start.PipelineName, reason),
            ended => GrantedRunLog<GrantedRunPerson>.GrantEnded(_logger, start.GrantId, start.PipelineName, ended),
            notAllowed => GrantedRunLog<GrantedRunPerson>.GrantNotCovering(_logger, start.GrantId, start.PipelineName, notAllowed));
        var judged = await RunGrantJudgment.Judge(
            _grants, _services, _time, start.GrantId, new RunPersonSubject(null, start.PipelineName, start.RunRoles), start.TenantId, refusals, _logger, cancellationToken)
            .ConfigureAwait(false);
        if (judged.HasSucceeded(out var person))
        {
            GrantedRunLog<GrantedRunPerson>.ActsAsPerson(_logger, start.PipelineName, person, start.GrantId);
        }

        return judged;
    }
}
