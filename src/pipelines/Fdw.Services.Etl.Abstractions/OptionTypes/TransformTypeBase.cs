using Fdw.Configuration;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Abstractions.OptionTypes;

/// <summary>
/// Abstract base class for transform types that define data transformations in ETL pipelines.
/// </summary>
public abstract class TransformTypeBase : TypeOptionBase<TransformTypeBase>, ITypeOption<int, TransformTypeBase>, ITransformType, IStageMemberShape
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TransformTypeBase"/> class.
    /// </summary>
    /// <param name="name">The name of this transform type.</param>
    /// <param name="displayName">The display name for UI presentation.</param>
    /// <param name="description">The description of what this transform does.</param>
    /// <param name="category">The category of this transform.</param>
    /// <param name="modifiesStructure">Whether this transform modifies the record structure.</param>
    /// <param name="canFilterRecords">Whether this transform can filter out records.</param>
    /// <param name="inputPorts">The named inputs this kind reads.</param>
    /// <param name="outputPorts">The named outputs this kind writes.</param>
    protected TransformTypeBase(
        string name,
        string displayName,
        string description,
        string category,
        bool modifiesStructure,
        bool canFilterRecords,
        IReadOnlyList<string> inputPorts,
        IReadOnlyList<string> outputPorts)
        : base(name)
    {
        InputPorts = inputPorts;
        OutputPorts = outputPorts;
        DisplayName = displayName;
        Description = description;
        Category = category;
        ModifiesStructure = modifiesStructure;
        CanFilterRecords = canFilterRecords;
    }

    /// <inheritdoc />
    public new string Category { get; }

    /// <inheritdoc />
    public new string DisplayName { get; }

    /// <inheritdoc />
    public new string Description { get; }

    /// <inheritdoc />
    public bool ModifiesStructure { get; }

    /// <inheritdoc />
    public bool CanFilterRecords { get; }

    /// <inheritdoc />
    public IReadOnlyList<string> InputPorts { get; }

    /// <inheritdoc />
    public IReadOnlyList<string> OutputPorts { get; }

    /// <inheritdoc />
    /// <remarks>
    /// Row-at-a-time transforms (map, filter, calculate, lookup) keep this <see langword="false"/>; a
    /// set-based one such as an aggregate overrides it.
    /// </remarks>
    public virtual bool RequiresCompleteInput => false;

    /// <inheritdoc />
    /// <remarks>A kind that owns body members overrides this; the default is none.</remarks>
    public virtual IReadOnlyList<StageMember> Members => Array.Empty<StageMember>();

    /// <summary>Tells whether a stage of this kind, as configured, rejects records instead of passing or dropping them.</summary>
    /// <param name="configuration">The stage's configuration.</param>
    /// <returns><see langword="true"/> when the stage can reject a record; a graph then needs an error output to take them. The default is <see langword="false"/>.</returns>
    public virtual bool RejectsRecords(IGenericConfiguration configuration) => false;

    /// <inheritdoc />
    [ExcludeFromCodeCoverage] // Abstract method - implementation coverage tested in derived classes
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public abstract Task<Result<IDictionary<string, object?>>> Transform(
        IDictionary<string, object?> input,
        IGenericConfiguration configuration,
        ITransformContext context,
        CancellationToken cancellationToken = default);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public virtual async Task<Result<IEnumerable<IDictionary<string, object?>>>> TransformBatch(
        IEnumerable<IDictionary<string, object?>> inputs,
        IGenericConfiguration configuration,
        ITransformContext context,
        CancellationToken cancellationToken = default)
    {
        // Default implementation processes records one at a time
        var results = new List<IDictionary<string, object?>>();
        foreach (var input in inputs)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var result = await Transform(input, configuration, context, cancellationToken).ConfigureAwait(false);
            if (result.IsCancelled)
            {
                return result.PassUp<IEnumerable<IDictionary<string, object?>>>();
            }

            if (!result.HasSucceeded(out var resultValue))
            {
                if (configuration is { } config)
                {
                    // Continue on error behavior can be determined by the pipeline
                    context.ReportError(result.FailureReason().Message, input);
                    continue;
                }
                return result.PassUp<IEnumerable<IDictionary<string, object?>>>();
            }
            if (resultValue != null)
            {
                results.Add(resultValue);
            }
        }
        return Result<IEnumerable<IDictionary<string, object?>>>.Succeeded(results);
    }

    /// <summary>
    /// Maps a neutral transform-operation spec (the HTTP request DTO, read through
    /// <see cref="ITransformOperationSpec"/>) onto this option's own typed child configuration
    /// collection(s) on <paramref name="target"/>. Mirrors how <see cref="Transform"/> takes an
    /// <see cref="IGenericConfiguration"/> and casts internally — each option validates its own
    /// required parameters and fails loud when they are absent (no silent pass-through).
    /// </summary>
    /// <param name="spec">The neutral operation spec to map from.</param>
    /// <param name="target">The parent transform configuration to populate (cast internally by each option).</param>
    /// <param name="logger">The logger used for the log-and-return MessageLogging failure.</param>
    /// <returns>Success once the option's typed children are populated; failure when required params are missing.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public abstract Result MapSpecToConfiguration(ITransformOperationSpec spec, IGenericConfiguration target, ILogger logger);
}
