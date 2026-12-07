using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Commands.Data.Abstractions;

/// <summary>A column whose value on the record is null is left unwritten: the row keeps what it holds.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(UpdateNullHandlings), "Skip", RestrictToCurrentCompilation = true)]
public sealed class SkipUpdateNullHandling : UpdateNullHandlingBase
{
    /// <summary>Initializes a new instance of the <see cref="SkipUpdateNullHandling"/> class.</summary>
    public SkipUpdateNullHandling()
        : base(2, "Skip")
    {
    }

    /// <inheritdoc />
    public override bool Writes(object? value) => !IsNull(value);
}
