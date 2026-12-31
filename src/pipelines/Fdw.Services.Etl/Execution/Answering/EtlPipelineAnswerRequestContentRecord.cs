using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Data;

namespace Fdw.Services.Etl.Execution.Answering;

/// <summary>A pipeline or transformation a kept question was asked with (FDW-11040).</summary>
[ExcludeFromCodeCoverage]
[GenerateMapper]
public sealed class EtlPipelineAnswerRequestContentRecord
{
    /// <summary>The row.</summary>
    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary>The request.</summary>
    public Guid RequestId { get; set; }

    /// <summary>Whether it is a pipeline or a transformation.</summary>
    public string ContributorKind { get; set; } = string.Empty;

    /// <summary>Its id.</summary>
    public Guid ContributorId { get; set; }

    /// <summary>The fingerprint of its content.</summary>
    public string Fingerprint { get; set; } = string.Empty;
}
