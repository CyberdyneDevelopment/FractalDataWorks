using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Commands.Data.Abstractions;

/// <summary>A null value on the record is written: the column is set to null.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(UpdateNullHandlings), "Write", RestrictToCurrentCompilation = true)]
public sealed class WriteUpdateNullHandling : UpdateNullHandlingBase
{
    /// <summary>Initializes a new instance of the <see cref="WriteUpdateNullHandling"/> class.</summary>
    public WriteUpdateNullHandling()
        : base(1, "Write")
    {
    }

    /// <inheritdoc />
    public override bool Writes(object? value) => true;
}
