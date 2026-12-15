using Fdw.Collections;

namespace Fdw.Data.Options;

/// <summary>The base of the owner kinds of a data configuration rule (FDW-6454) and of a data set (FDW-8784).</summary>
public abstract class DataOptionOwnerKindBase : TypeOptionBase<DataOptionOwnerKindBase>, IDataOptionOwnerKind
{
    /// <summary>Initializes a new instance of the <see cref="DataOptionOwnerKindBase"/> class as the 1.8.0 constructor made it: a kind of owner of a data configuration rule, and of no data set.</summary>
    /// <remarks>
    /// Kept beside the constructor that states both uses so that an owner kind written for 1.8.0 compiles unchanged. In 1.8.0 the collection served data configuration rules only and
    /// a data set had no owner kind, so the kind this makes owns rules and owns no data set. A kind that serves data sets states both flags through the other constructor.
    /// </remarks>
    /// <param name="name">The kind's name.</param>
    protected DataOptionOwnerKindBase(string name)
        : this(name, ownsRules: true, ownsDataSets: false)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="DataOptionOwnerKindBase"/> class.</summary>
    /// <param name="name">The kind's name.</param>
    /// <param name="ownsRules">Whether a data configuration rule may be owned by this kind.</param>
    /// <param name="ownsDataSets">Whether a data set may be owned by this kind.</param>
    protected DataOptionOwnerKindBase(string name, bool ownsRules, bool ownsDataSets)
        : base(name)
    {
        OwnsRules = ownsRules;
        OwnsDataSets = ownsDataSets;
    }

    /// <inheritdoc />
    public bool OwnsRules { get; }

    /// <inheritdoc />
    public bool OwnsDataSets { get; }
}
