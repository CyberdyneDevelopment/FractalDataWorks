using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// A failure in a known category that the platform says a failure threshold does not count, and that is not a refusal (FDW-6065): a throttled call
/// (TooManyRequests) is one. It was told as a refusal before, because the one flag said both.
/// </summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(RunFailureKinds), "ClassifiedNotCounted")]
public sealed class ClassifiedNotCountedRunFailureKind : RunFailureKindBase
{
    /// <summary>Initializes a new instance of the <see cref="ClassifiedNotCountedRunFailureKind"/> class.</summary>
    public ClassifiedNotCountedRunFailureKind()
        : base("ClassifiedNotCounted", true, false, false)
    {
    }

    /// <inheritdoc />
    public override string Describe(RunFailureClassification failure) =>
        $"The run failed with a {failure.Category} failure ({failure.Code}), which is {(failure.Transient ? "transient" : "not transient")} and which a failure threshold does not count";
}
