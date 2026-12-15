using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Buffering;

/// <summary>A call into a full queue is refused at once, and the writer logs it: the caller is never slowed, and the call is not written.</summary>
[TypeOption(typeof(FullQueueRules), "Refuse")]
public sealed class RefuseFullQueueRule : FullQueueRuleBase
{
    /// <summary>Initializes a new instance of the <see cref="RefuseFullQueueRule"/> class.</summary>
    public RefuseFullQueueRule()
        : base(2, "Refuse")
    {
    }

    /// <inheritdoc />
    public override Task<bool> WhenFull(SemaphoreSlim room, CancellationToken cancellationToken = default) => Task.FromResult(false);

    /// <inheritdoc />
    public override bool WhenFullNow(SemaphoreSlim room) => false;
}
