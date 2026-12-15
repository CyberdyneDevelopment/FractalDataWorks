using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections;

namespace Fdw.Services.Buffering;

/// <summary>Base of the <see cref="FullQueueRules"/> options.</summary>
public abstract class FullQueueRuleBase : TypeOptionBase<FullQueueRuleBase>, IFullQueueRule
{
    /// <summary>Initializes a new instance of the <see cref="FullQueueRuleBase"/> class.</summary>
    /// <param name="id">The option's id, unique in the collection.</param>
    /// <param name="name">The option's name.</param>
    protected FullQueueRuleBase(int id, string name)
        : base(id, name)
    {
    }

    /// <inheritdoc />
    public abstract Task<bool> WhenFull(SemaphoreSlim room, CancellationToken cancellationToken = default);

    /// <inheritdoc />
    public abstract bool WhenFullNow(SemaphoreSlim room);
}
