using Fdw.Services.Hosts.Abstractions;
using Fdw.Validation;
using FluentValidation;

namespace Fdw.Services.Hosts.Validation;

/// <summary>
/// Refuses a PipelineRuns row that names no host or no operational store. There is no default store: a host that carries out no runs states its store too.
/// </summary>
public sealed class HostPipelineRunsConfigurationValidator : FdwConfigurationValidator<IPipelineRunsImplementationConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="HostPipelineRunsConfigurationValidator"/> class.</summary>
    public HostPipelineRunsConfigurationValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Name is required: a PipelineRuns row is named for the host it configures");
        RuleFor(x => x.OperationalConnection).NotEmpty().WithMessage("OperationalConnection is required: a PipelineRuns row names the store the host's runs are kept in");
        RuleFor(x => x.HostsRuns).NotNull().WithMessage("HostsRuns is required: a PipelineRuns row states whether the host carries out runs");
        RuleFor(x => x.HostsQueuedRuns).NotNull().WithMessage("HostsQueuedRuns is required: a PipelineRuns row states whether the host takes up queued runs");
    }
}
