using Fdw.Collections;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>
/// Base class for the roles of a data test step. The role's name is <see cref="TypeOptionBase{TKey,T}.Name"/>.
/// </summary>
public abstract class DataTestStepRoleBase : TypeOptionBase<DataTestStepRoleBase>, IDataTestStepRole
{
    /// <summary>Initializes a new instance of the <see cref="DataTestStepRoleBase"/> class.</summary>
    /// <param name="name">The role's name.</param>
    /// <param name="takesPredecessorKeyword">Whether a step of this role is read by the keyword of the step before it.</param>
    protected DataTestStepRoleBase(string name, bool takesPredecessorKeyword)
        : base(name)
    {
        TakesPredecessorKeyword = takesPredecessorKeyword;
    }

    /// <inheritdoc />
    public bool TakesPredecessorKeyword { get; }

    /// <inheritdoc />
    public abstract void Place(DataTestDialectWords words, string word);
}
