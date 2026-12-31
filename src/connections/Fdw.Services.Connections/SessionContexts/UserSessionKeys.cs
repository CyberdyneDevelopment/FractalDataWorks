using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Connections;

/// <summary>
/// The values of the keys a host adds to a person's session (<see cref="IUserSessionKey"/>). They are read before the connection is opened, by <see cref="Prepare"/>, and taken from memory as its session is
/// planned, by <see cref="Of"/>. The gateways prepare them for every command; a connection that is opened without a gateway prepares them itself.
/// </summary>
/// <remarks>
/// A value that was not prepared, could not be read or is too long never becomes an empty one: the command fails. An empty value would only hide rows, but the connection that carried it would say something about the
/// person that is not so.
/// </remarks>
public sealed class UserSessionKeys
{
    /// <summary>The most characters a value may have: what one session value of SQL Server holds.</summary>
    public const int LongestValue = 8000;

    // From this many people on, those nobody asked for lately are dropped as another is read.
    private const int ManyPeople = 1000;

    private static readonly string[] OwnNames = ["UserId", "TenantId", "System", "TenantRun"];

    private readonly IReadOnlyList<IUserSessionKey> _keys;
    private readonly TimeProvider _time;
    private readonly ILogger<UserSessionKeys> _logger;
    private readonly AsyncLocal<bool> _isReading = new();
    private readonly ConcurrentDictionary<Person, Held> _held = new();
    private readonly Lock _gate = new();

    // The reads that are under way; touched only inside the gate.
    private readonly Dictionary<Person, Task<Result>> _reads = [];

    /// <summary>Initializes a new instance of the <see cref="UserSessionKeys"/> class.</summary>
    /// <param name="keys">The keys the host adds.</param>
    /// <param name="time">The clock a value's age is judged by.</param>
    /// <param name="logger">The logger.</param>
    /// <exception cref="InvalidOperationException">A key's name cannot be a key's name, is one of the framework's own, or is there twice.</exception>
    public UserSessionKeys(IEnumerable<IUserSessionKey> keys, TimeProvider time, ILogger<UserSessionKeys>? logger = null)
    {
        _keys = [.. keys];
        _time = time;
        _logger = logger ?? NullLogger<UserSessionKeys>.Instance;
        var names = new HashSet<string>(OwnNames, StringComparer.OrdinalIgnoreCase);
        if (_keys.FirstOrDefault(key => !IsName(key.Name) || !names.Add(key.Name)) is { } wrong)
        {
            throw new InvalidOperationException(UserSessionKeysLog<UserSessionKeys>.NameNotUsable(_logger, wrong.Name).Message);
        }
    }

    [StructLayout(LayoutKind.Auto)]
    private readonly record struct Person(Guid UserId, Guid? TenantId);

    private sealed record Held(IReadOnlyList<UserSessionKeyValue> Values, DateTimeOffset ReadAt);

    /// <summary>Gets how old a value may be before the next command reads it again, and so how long a change takes to be in force.</summary>
    public static TimeSpan RefreshAfter { get; } = TimeSpan.FromSeconds(10);

    // How old a value may be when a session takes it: one that no command has prepared for this long says nothing about now.
    private static TimeSpan UsableFor { get; } = TimeSpan.FromMinutes(1);

    /// <summary>Gets the keys of this host; <see langword="null"/> while it adds none. Set as the host starts, before anything else in it does, and taken back as it stops.</summary>
    public static UserSessionKeys? InForce { get; internal set; }

    /// <summary>Reads the values the caller's session needs, unless they were read a moment ago.</summary>
    /// <param name="caller">Who the command runs as; only a signed-in person has values.</param>
    /// <param name="cancellationToken">Ends the wait.</param>
    /// <returns>Success, also for a caller without values and in a host without keys; or the failure of the value that could not be read, and then the command does not run.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Task<Result> Prepare(IAuthenticationContext? caller, CancellationToken cancellationToken = default) =>
        InForce is { _keys.Count: > 0 } keys && PersonOf(caller) is { } person
            ? keys.Read(person, cancellationToken)
            : Task.FromResult<Result>(Result.Succeeded());

    /// <summary>Says which keys the session of a person carries.</summary>
    /// <param name="userId">The person.</param>
    /// <param name="tenantId">The tenant they act in, or <see langword="null"/>.</param>
    /// <returns>Every key of the host with its value; none in a host without keys.</returns>
    /// <exception cref="InvalidOperationException">The values were not prepared.</exception>
    public static IReadOnlyList<UserSessionKeyValue> Of(Guid userId, Guid? tenantId)
    {
        if (InForce is not { _keys.Count: > 0 } keys)
        {
            return [];
        }

        return keys._held.TryGetValue(new Person(userId, tenantId), out var held) && keys._time.GetUtcNow() - held.ReadAt < UsableFor
            ? held.Values
            : throw new InvalidOperationException(UserSessionKeysLog<UserSessionKeys>.NotPrepared(keys._logger, userId).Message);
    }

    private static Person? PersonOf(IAuthenticationContext? caller) =>
        caller is { IsSystemContext: false, IsAuthenticated: true } and not TenantRunAuthenticationContext && Guid.TryParse(caller.UserId, out var userId)
            ? new Person(userId, caller.ActiveTenantId)
            : null;

    private static bool IsName(string name) => name.Length > 0 && char.IsAsciiLetter(name[0]) && name.All(char.IsAsciiLetterOrDigit);

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Read(Person person, CancellationToken cancellationToken)
    {
        if (_isReading.Value)
        {
            return Failure.From(UserSessionKeysLog<UserSessionKeys>.ReadAsThePerson(_logger, person.UserId));
        }

        if (_held.TryGetValue(person, out var held) && _time.GetUtcNow() - held.ReadAt < RefreshAfter)
        {
            return Result.Succeeded();
        }

        // Commands that need the value at the same moment share one read, which belongs to none of them: the one that began it may be cancelled.
        Task<Result> read;
        lock (_gate)
        {
            if (!_reads.TryGetValue(person, out var underWay))
            {
                underWay = Task.Run(() => ReadAll(person, CancellationToken.None), CancellationToken.None);
                _reads.Add(person, underWay);
            }

            read = underWay;
        }

        return await read.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> ReadAll(Person person, CancellationToken cancellationToken)
    {
        _isReading.Value = true;
        try
        {
            var readAt = _time.GetUtcNow();
            var values = new List<UserSessionKeyValue>(_keys.Count);
            foreach (var key in _keys)
            {
                var read = await key.ValueOf(person.UserId, person.TenantId, cancellationToken).ConfigureAwait(false);
                if (read.IsCancelled)
                {
                    return read.PassUp();
                }

                if (!read.HasSucceeded(out var value) || value is null)
                {
                    return read.Caused(UserSessionKeysLog<UserSessionKeys>.NotRead(_logger, key.Name, person.UserId, read.CurrentMessage)).PassUp();
                }

                if (value.Length > LongestValue || !value.All(char.IsAscii))
                {
                    return Failure.From(UserSessionKeysLog<UserSessionKeys>.ValueNotUsable(_logger, key.Name, person.UserId, value.Length, LongestValue));
                }

                values.Add(new UserSessionKeyValue(key.Name, value));
            }

            _held[person] = new Held(values, readAt);
            DropTheLongUnasked(readAt);
            return Result.Succeeded();
        }
        catch (Exception ex)
        {
            return Failure.From(UserSessionKeysLog<UserSessionKeys>.ReadThrew(_logger, ex, person.UserId));
        }
        finally
        {
            lock (_gate)
            {
                _reads.Remove(person);
            }
        }
    }

    private void DropTheLongUnasked(DateTimeOffset now)
    {
        if (_held.Count < ManyPeople)
        {
            return;
        }

        foreach (var (person, held) in _held)
        {
            if (now - held.ReadAt >= UsableFor)
            {
                _held.TryRemove(new KeyValuePair<Person, Held>(person, held));
            }
        }
    }
}
