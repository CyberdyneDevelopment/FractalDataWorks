using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Abstractions;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Logging;

namespace Fdw.Services.Etl.Pipelines;

/// <summary>
/// Base class for pipelines that provides IGenericService implementation.
/// </summary>
public abstract class EtlPipelineBase : IEtlPipeline
{
    private readonly ILogger<EtlPipelineBase> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="EtlPipelineBase"/> class.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    protected EtlPipelineBase(ILogger<EtlPipelineBase>? logger = null)
    {
        _logger = logger ?? NullLogger<EtlPipelineBase>.Instance;
    }

    /// <inheritdoc />
    public abstract string Id { get; }

    /// <inheritdoc />
    public abstract string Name { get; }

    /// <inheritdoc />
    public abstract string PipelineType { get; }

    /// <inheritdoc />
    public abstract bool IsExecuting { get; }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public abstract Task<Result<IEtlPipelineExecutionResult>> Execute(CancellationToken cancellationToken = default);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public abstract Task<Result<IEtlPipelineExecutionResult>> Execute(PipelineExecutionOptions options, CancellationToken cancellationToken = default);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public abstract Task<Evaluated<IEtlPipelineExecutionResult>> Evaluate(PipelineExecutionOptions options, CancellationToken cancellationToken = default);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public abstract Result Validate();

    #region IGenericService Explicit Implementation

    /// <inheritdoc />
    string IPlatformService.ServiceType => PipelineType;

    /// <inheritdoc />
    bool IPlatformService.IsAvailable => !IsExecuting;

    /// <inheritdoc />
    [ReturnsResultCodes(90004)]
    Task<Result<T>> IGenericService.Execute<T>(IGenericCommand command, CancellationToken cancellationToken)
    {
        return Task.FromResult<Result<T>>(Failure.From(EtlLog<EtlPipelineBase>.CommandExecutionNotSupported(_logger, Name)));
    }

    /// <inheritdoc />
    [ReturnsResultCodes(90004)]
    Task<Result> IGenericService.Execute(IGenericCommand command, CancellationToken cancellationToken)
    {
        return Task.FromResult<Result>(Failure.From(EtlLog<EtlPipelineBase>.CommandExecutionNotSupported(_logger, Name)));
    }

    #endregion

    #region IDisposable Implementation

    /// <summary>
    /// Releases resources used by the pipeline.
    /// </summary>
    public virtual void Dispose()
    {
        // Default implementation - derived classes can override to dispose resources
        GC.SuppressFinalize(this);
    }

    #endregion
}
