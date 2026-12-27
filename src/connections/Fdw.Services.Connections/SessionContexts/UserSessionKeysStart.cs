using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;

namespace Fdw.Services.Connections;

/// <summary>Puts the host's session keys in force before any other service of the host starts, so no command of a person runs without them.</summary>
internal sealed class UserSessionKeysStart : IHostedLifecycleService
{
    private readonly UserSessionKeys _keys;

    /// <summary>Initializes a new instance of the <see cref="UserSessionKeysStart"/> class.</summary>
    /// <param name="keys">The host's keys.</param>
    public UserSessionKeysStart(UserSessionKeys keys)
    {
        _keys = keys;
    }

    /// <inheritdoc />
    public Task StartingAsync(CancellationToken cancellationToken)
    {
        UserSessionKeys.InForce = _keys;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <inheritdoc />
    public Task StartedAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <inheritdoc />
    public Task StoppingAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <inheritdoc />
    public Task StoppedAsync(CancellationToken cancellationToken)
    {
        if (ReferenceEquals(UserSessionKeys.InForce, _keys))
        {
            UserSessionKeys.InForce = null;
        }

        return Task.CompletedTask;
    }
}
