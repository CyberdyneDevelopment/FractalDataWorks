using Fdw.Collections;

namespace Fdw.Services.Etl.Abstractions.OptionTypes;

/// <summary>
/// Base class for the options of <see cref="ValueSourceKinds"/>, using the CRTP pattern.
/// </summary>
public abstract class ValueSourceKindBase : TypeOptionBase<ValueSourceKindBase>, IValueSourceKind
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ValueSourceKindBase"/> class.
    /// </summary>
    /// <param name="name">The option name.</param>
    /// <param name="requiresSequenceName">Whether the kind names a sequence (with an optional schema and database).</param>
    /// <param name="requiresSequenceOrder">Whether the kind needs ordering columns so a batch is numbered in a stated order.</param>
    /// <param name="requiresConstant">Whether the kind carries a constant value and the type that reads it.</param>
    /// <param name="requiresGuidColumn">Whether the column the kind fills must hold a Guid.</param>
    protected ValueSourceKindBase(string name, bool requiresSequenceName, bool requiresSequenceOrder, bool requiresConstant, bool requiresGuidColumn = false) : base(name, "ValueSourceKinds")
    {
        RequiresSequenceName = requiresSequenceName;
        RequiresSequenceOrder = requiresSequenceOrder;
        RequiresConstant = requiresConstant;
        RequiresGuidColumn = requiresGuidColumn;
    }

    /// <inheritdoc/>
    public bool RequiresSequenceName { get; }

    /// <inheritdoc/>
    public bool RequiresSequenceOrder { get; }

    /// <inheritdoc/>
    public bool RequiresConstant { get; }

    /// <inheritdoc/>
    public bool RequiresGuidColumn { get; }
}
