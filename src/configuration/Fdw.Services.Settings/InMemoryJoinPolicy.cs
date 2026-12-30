using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.ServiceTypes;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Settings.Configuration;
using Fdw.Services.Settings.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Settings;

/// <summary>
/// The default <see cref="IInMemoryJoinPolicy"/> (FDW-8053): the platform's server setting when its row is active, else the value
/// <see cref="InMemoryJoinOption"/> declares, which a host overrides at registration.
/// </summary>
/// <remarks>
/// <para>
/// The row is read from the server settings provider: its domain record first, then the member. No domain record, or an inactive row, is a setting
/// the server does not state. A read that fails is a failure and never the declared value, and so is a domain record whose member is missing, and a
/// stated value that is not a boolean.
/// </para>
/// <para>
/// A read of the setting never starts inside another. Where the settings are kept in files, the read goes through a connection that can join in
/// memory and holds this policy. The read joins nothing today; one that met a join on key texts differing only in case would ask for the setting
/// being read, and is refused.
/// </para>
/// </remarks>
public sealed class InMemoryJoinPolicy : IInMemoryJoinPolicy
{
    private const string SettingName = SettingDefinitions.InMemoryJoinIgnoresCase;
    private const string SourceSetting = "the server setting";
    private const string SourceDeclared = "the declared default";

    // Set in the flow that is reading the setting, and static so that the read is known whichever instance the join it meets holds.
    private static readonly AsyncLocal<bool> Reading = new();

    private readonly IServerSettingConfigurationProvider _settings;
    private readonly ILogger<InMemoryJoinPolicy> _logger;

    /// <summary>Initializes a new instance of the <see cref="InMemoryJoinPolicy"/> class.</summary>
    /// <param name="settings">The server settings the platform's choice is read from.</param>
    /// <param name="logger">The logger.</param>
    public InMemoryJoinPolicy(IServerSettingConfigurationProvider settings, ILogger<InMemoryJoinPolicy>? logger = null)
    {
        _settings = settings;
        _logger = logger ?? NullLogger<InMemoryJoinPolicy>.Instance;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<bool>> IgnoresCase(CancellationToken cancellationToken = default)
    {
        if (Reading.Value)
        {
            return Failure.From(InMemoryJoinLog<InMemoryJoinPolicy>.ReadMetItsOwnJoin(_logger, SettingName));
        }

        // Why set inside this asynchronous method: the change reaches every call the read makes and no caller, and ends when the method does.
        Reading.Value = true;
        var records = await _settings.Get(Named(), cancellationToken).ConfigureAwait(false);
        if (records.IsCancelled) return records.PassUp<bool>();

        if (!records.HasSucceeded(out var recordsValue))
        {
            return Unread(records.PassUp(), records.FailureReason().Message, cancellationToken);
        }

        if (recordsValue is not { } page)
        {
            return Failure.From(InMemoryJoinLog<InMemoryJoinPolicy>.SettingUnread(_logger, SettingName, records.NoValueReason().Message));
        }

        var found = await page.Items.ToListAsync(cancellationToken).ConfigureAwait(false);
        if (page.Outcome.IsCancelled) return page.Outcome.PassUp<bool>();

        if (page.Outcome.IsFailure)
        {
            return Unread(page.Outcome, page.Outcome.FailureReason().Message, cancellationToken);
        }

        return found.Count > 0 ? await Row(cancellationToken).ConfigureAwait(false) : Declared();
    }

    // The domain records that carry the setting's name: current rows only, which is what a domain query reads.
    private static DomainQuery Named() => new(
        new FilterExpression
        {
            Root = new FilterCondition
            {
                PropertyName = nameof(IServerSettingImplementationConfiguration.Name),
                Operator = FilterOperators.ByName("Equal"),
                Value = SettingName,
            },
        },
        null,
        0,
        1,
        false,
        null);

    // What the row of a setting that has a domain record states. A record with no member is a broken row, not a setting nobody stated.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<bool>> Row(CancellationToken cancellationToken)
    {
        var read = await _settings.Get(SettingName, cancellationToken).ConfigureAwait(false);
        if (read.IsCancelled) return read.PassUp<bool>();

        if (!read.HasSucceeded(out var readValue))
        {
            return Unread(read.PassUp(), read.FailureReason().Message, cancellationToken);
        }

        if (readValue is not { } row)
        {
            return Failure.From(InMemoryJoinLog<InMemoryJoinPolicy>.SettingRowIncomplete(_logger, SettingName));
        }

        return row.IsActive ? Stated(row.SettingValue) : Declared();
    }

    [ReturnsResultCodes(91010)]
    [ReturnsCodesOfArgument(nameof(read))]
    private Result<bool> Unread(Result read, string reason, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return read.Caused(InMemoryJoinLog<InMemoryJoinPolicy>.SettingUnread(_logger, SettingName, reason)).PassUp<bool>();
    }

    [ReturnsResultCodes(22953)]
    private Result<bool> Stated(string value)
    {
        if (!bool.TryParse(value, out var stated))
        {
            return Failure.From(InMemoryJoinLog<InMemoryJoinPolicy>.SettingNotBoolean(_logger, SettingName, value));
        }

        InMemoryJoinLog<InMemoryJoinPolicy>.Resolved(_logger, stated, SourceSetting);
        return Result<bool>.Succeeded(stated);
    }

    [ReturnsResultCodes(22951)]
    private Result<bool> Declared()
    {
        if (ServiceTypeDefaults.TryResolve(InMemoryJoinOption.Instance, InMemoryJoinOption.InMemoryJoinIgnoresCase, out var declared) && declared is bool answer)
        {
            InMemoryJoinLog<InMemoryJoinPolicy>.Resolved(_logger, answer, SourceDeclared);
            return Result<bool>.Succeeded(answer);
        }

        return Failure.From(InMemoryJoinLog<InMemoryJoinPolicy>.SettingNotDeclared(_logger));
    }
}
