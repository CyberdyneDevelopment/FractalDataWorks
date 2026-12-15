using Fdw.Collections;

namespace Fdw.Data.Options;

/// <summary>A kind of owner: of a data configuration rule (FDW-6454) or of a data set (FDW-8784).</summary>
public interface IDataOptionOwnerKind : ITypeOption<int, DataOptionOwnerKindBase>
{
    /// <summary>Gets the name a console shows for this option (FDW-6342); every option is a type option, which states one.</summary>
    string DisplayName { get; }

    /// <summary>Gets whether a data configuration rule may be owned by this kind (FDW-8784): each use of the collection states which kinds it accepts, and this is the rule's.</summary>
    bool OwnsRules { get; }

    /// <summary>Gets whether a data set may be owned by this kind (FDW-8784): each use of the collection states which kinds it accepts, and this is the data set's.</summary>
    bool OwnsDataSets { get; }
}
