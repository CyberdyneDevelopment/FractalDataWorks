using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Buffering;

/// <summary>A call into a full queue waits for room: no call is lost or put out of order, and the caller is slowed to the writer's pace.</summary>
[TypeOption(typeof(FullQueueRules), "Wait")]
public sealed class WaitFullQueueRule : FullQueueRuleBase
{
    /// <summary>Initializes a new instance of the <see cref="WaitFullQueueRule"/> class.</summary>
    public WaitFullQueueRule()
        : base(1, "Wait")
    {
    }

    /// <inheritdoc />
    /// <remarks>Waiting callers are let in in the order they came.</remarks>
    public override async Task<bool> WhenFull(SemaphoreSlim room, CancellationToken cancellationToken = default)
    {
        await room.WaitAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <inheritdoc />
    public override bool WhenFullNow(SemaphoreSlim room)
    {
        room.Wait();
        return true;
    }
}
