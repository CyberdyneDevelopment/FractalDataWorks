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
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="InMemoryJoinPolicy"/> class.</summary>
    /// <param name="settings">The server settings the platform's choice is read from.</param>
    /// <param name="logger">The logger.</param>
    public InMemoryJoinPolicy(IServerSettingConfigurationProvider settings, ILogger<InMemoryJoinPolicy>? logger = null)
    {
        _settings = settings;
        _logger = logger ?? NullLogger<InMemoryJoinPolicy>.Instance;
    }

    /// <inheritdoc/>
    public async Task<IGenericResult<bool>> IgnoresCase(CancellationToken cancellationToken = default)
    {
        if (Reading.Value)
        {
            return GenericResult<bool>.Failure(InMemoryJoinLog.ReadMetItsOwnJoin(_logger, SettingName));
        }

        // Why set inside this asynchronous method: the change reaches every call the read makes and no caller, and ends when the method does.
        Reading.Value = true;
        var records = await _settings.Get(Named(), cancellationToken).ConfigureAwait(false);
        if (records.IsFailure)
        {
            return Unread(records, records.FailureReason().Message, cancellationToken);
        }

        if (records.Value is not { } page)
        {
            return GenericResult<bool>.Failure(InMemoryJoinLog.SettingUnread(_logger, SettingName, records.NoValueReason().Message));
        }

        var found = await page.Items.ToListAsync(cancellationToken).ConfigureAwait(false);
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
    private async Task<IGenericResult<bool>> Row(CancellationToken cancellationToken)
    {
        var read = await _settings.Get(SettingName, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure)
        {
            return Unread(read, read.FailureReason().Message, cancellationToken);
        }

        if (read.Value is not { } row)
        {
            return GenericResult<bool>.Failure(InMemoryJoinLog.SettingRowIncomplete(_logger, SettingName));
        }

        return row.IsActive ? Stated(row.SettingValue) : Declared();
    }

    private IGenericResult<bool> Unread(IGenericResult read, string reason, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return GenericResult.Caused(read, InMemoryJoinLog.SettingUnread(_logger, SettingName, reason)).ToNewResult<bool>();
    }

    private IGenericResult<bool> Stated(string value)
    {
        if (!bool.TryParse(value, out var stated))
        {
            return GenericResult<bool>.Failure(InMemoryJoinLog.SettingNotBoolean(_logger, SettingName, value));
        }

        InMemoryJoinLog.Resolved(_logger, stated, SourceSetting);
        return GenericResult<bool>.Success(stated);
    }

    private IGenericResult<bool> Declared()
    {
        if (ServiceTypeDefaults.TryResolve(InMemoryJoinOption.Instance, InMemoryJoinOption.InMemoryJoinIgnoresCase, out var declared) && declared is bool answer)
        {
            InMemoryJoinLog.Resolved(_logger, answer, SourceDeclared);
            return GenericResult<bool>.Success(answer);
        }

        return GenericResult<bool>.Failure(InMemoryJoinLog.SettingNotDeclared(_logger));
    }
}
