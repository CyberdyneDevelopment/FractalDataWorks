using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Data.Transformations.Configuration;
using Fdw.Results;
using Fdw.Services.Etl.Logging;
using Fdw.Services.Pipelines.Abstractions.Content;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Content;

/// <summary>The content a run was started with (FDW-11040), which what it reads is compared with.</summary>
internal sealed class RunContentList
{
    private readonly IReadOnlyList<RunContentEntry> _entries;
    private readonly IPipelineContentForm? _form;

    /// <summary>Initializes a new instance of the <see cref="RunContentList"/> class.</summary>
    /// <param name="entries">The kept entries.</param>
    /// <param name="form">Makes the fingerprint of a transformation as it is read; null where entries alone are compared.</param>
    public RunContentList(IReadOnlyList<RunContentEntry> entries, IPipelineContentForm? form = null)
    {
        _entries = entries;
        _form = form;
    }

    /// <summary>Whether the list holds an entry: the same kind, id and fingerprint.</summary>
    /// <param name="current">The entry as it is read now.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    public bool Holds(RunContentEntry current) => _entries.Any(kept =>
        string.Equals(kept.Kind, current.Kind, StringComparison.Ordinal) && kept.Id == current.Id && string.Equals(kept.Fingerprint, current.Fingerprint, StringComparison.Ordinal));

    /// <summary>Judges a transformation the run has just read.</summary>
    /// <typeparam name="T">The class that logs.</typeparam>
    /// <param name="read">The transformation as read.</param>
    /// <param name="subject">The stage or component that runs it.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>Success when it is what the run was started with.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    public Result Holds<T>(ITransformationImplementationConfiguration read, string subject, ILogger<T> logger)
    {
        if (_form is null)
        {
            return Failure.From(PipelineContentLog<T>.RunContentNotRecorded(logger, subject));
        }

        var fingerprint = _form.Fingerprint(read);
        if (!fingerprint.HasSucceeded(out var value) || value is null)
        {
            return fingerprint.PassUp();
        }

        return Holds(new RunContentEntry(RunContentKinds.Transformation, read.Id, read.Name, value))
            ? Result.Succeeded()
            : Failure.From(PipelineContentLog<T>.RunContentChanged(logger, subject, RunContentKinds.Transformation, read.Name));
    }
}
