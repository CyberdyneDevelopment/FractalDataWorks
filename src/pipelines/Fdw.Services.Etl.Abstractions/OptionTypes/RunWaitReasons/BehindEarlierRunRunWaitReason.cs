using Fdw.Collections.Attributes;

namespace Fdw.Services.Etl.Abstractions.OptionTypes;

/// <summary>A run of the same pipeline arrived earlier, and goes first.</summary>
[TypeOption(typeof(RunWaitReasons), "BehindEarlierRun")]
public sealed class BehindEarlierRunRunWaitReason : RunWaitReasonBase
{
    /// <summary>Initializes a new instance of the <see cref="BehindEarlierRunRunWaitReason"/> class.</summary>
    public BehindEarlierRunRunWaitReason() : base("BehindEarlierRun", "A run of the same pipeline arrived earlier, and goes first.")
    {
    }
}
