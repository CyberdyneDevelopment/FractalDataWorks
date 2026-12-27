using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Operations.Abstractions.Execution;

namespace Fdw.Services.Settings;

/// <summary>
/// Well-known setting name constants used throughout the system, plus the
/// authoritative registry of server settings the platform recognizes.
/// These names correspond to <c>ServerSetting.SettingName</c> values in the database.
/// </summary>
public static class SettingDefinitions
{
    /// <summary>
    /// The largest page a paginated list endpoint returns, whatever <c>?take=</c> asks for.
    /// DataType: Int32. Must be positive.
    /// </summary>
    /// <remarks>
    /// Required: a list request fails when it resolves to nothing positive. It resolves server, then
    /// tenant, then role, so a tenant or role can raise or lower it.
    /// </remarks>
    public const string MaxPaginationSize = "MaxPaginationSize";

    /// <summary>
    /// The page a paginated list endpoint returns when the request names no <c>?take=</c>.
    /// DataType: Int32. Must be positive; a value above <see cref="MaxPaginationSize"/> is capped to it.
    /// </summary>
    /// <remarks>
    /// Required, and resolved like <see cref="MaxPaginationSize"/>. It replaced a hard-coded 100 that
    /// nothing could override.
    /// </remarks>
    public const string DefaultPaginationSize = "DefaultPaginationSize";

    /// <summary>
    /// The largest page a caller authenticated with an API key may ask for (FDW-1209).
    /// DataType: Int32. Zero or more; 0 means no limit.
    /// </summary>
    /// <remarks>
    /// An API key is a service running unattended, and a page cut short is wrong data to it, so the limit that protects an
    /// interactive caller does not apply unless an operator sets one here. Required: a request from an API key fails when the
    /// setting is absent or negative, because an absent setting must never read as no limit. It resolves server, then tenant,
    /// then role, like <see cref="MaxPaginationSize"/>.
    /// </remarks>
    public const string ApiKeyMaxPaginationSize = "ApiKeyMaxPaginationSize";

    /// <summary>
    /// The page a caller authenticated with an API key gets when the request names no <c>take</c> (FDW-1209).
    /// DataType: Int32. Zero or more; 0 means no limit, so every row is returned.
    /// </summary>
    /// <remarks>
    /// Required, and resolved like <see cref="ApiKeyMaxPaginationSize"/>. A value above a non-zero
    /// <see cref="ApiKeyMaxPaginationSize"/> is capped to it.
    /// </remarks>
    public const string ApiKeyDefaultPaginationSize = "ApiKeyDefaultPaginationSize";

    /// <summary>
    /// The most rows a data query may read to filter or sort on a calculated field, which only exists after the rows are read
    /// (FDW-1045). DataType: Int32. Must be positive.
    /// </summary>
    /// <remarks>
    /// Required, and resolved like <see cref="MaxPaginationSize"/> on every data query, so a missing setting fails the first
    /// query and not only the ones that name a calculated field. A query that would read more is refused, never cut short.
    /// </remarks>
    public const string MaxCalculatedFilterRows = "MaxCalculatedFilterRows";

    /// <summary>
    /// The most results one calculation array may define (FDW-1209). DataType: Int32. Must be positive.
    /// </summary>
    /// <remarks>
    /// Required: a run that applies a Built transformation reads it when it starts, and a missing or non-positive value fails
    /// the run naming the setting; no limit is assumed.
    /// </remarks>
    public const string MaxCalculationResults = "MaxCalculationResults";

    /// <summary>
    /// The most nodes one calculation array may have across all its formulas (FDW-1209). DataType: Int32. Must be positive.
    /// </summary>
    /// <remarks>Required, and resolved like <see cref="MaxCalculationResults"/>.</remarks>
    public const string MaxCalculationNodes = "MaxCalculationNodes";

    /// <summary>
    /// The deepest nesting one formula of a calculation array may have (FDW-1209). DataType: Int32. Must be positive.
    /// </summary>
    /// <remarks>Required, and resolved like <see cref="MaxCalculationResults"/>.</remarks>
    public const string MaxCalculationDepth = "MaxCalculationDepth";

    /// <summary>
    /// The most rows one table output of a calculation set may hold (FDW-1231). DataType: Int32. Must be positive.
    /// </summary>
    /// <remarks>Required, and resolved like <see cref="MaxCalculationResults"/>.</remarks>
    public const string MaxSetOutputRows = "MaxSetOutputRows";

    /// <summary>
    /// The most rows a lookup table of a calculation set may hold (FDW-1231). DataType: Int32. Must be positive.
    /// </summary>
    /// <remarks>Required, and resolved like <see cref="MaxCalculationResults"/>.</remarks>
    public const string MaxSetLookupRows = "MaxSetLookupRows";

    /// <summary>
    /// The secret manager connection credentials are stored in (FDW-1086).
    /// DataType: String. Required to store a connection's credentials.
    /// </summary>
    /// <remarks>
    /// A server setting the platform states: when it is empty, storing a connection's credentials fails rather than
    /// guessing a secret manager. Callers never name one; the server writes each credential here.
    /// </remarks>
    public const string ConnectionCredentialSecretManager = "ConnectionCredentialSecretManager";

    /// <summary>
    /// How long a set-password link works after an administrator creates it, in minutes (FDW-941).
    /// DataType: Int32. Must be positive.
    /// </summary>
    /// <remarks>Required: creating a link fails when it resolves to nothing positive.</remarks>
    public const string PasswordLinkLifetimeMinutes = "PasswordLinkLifetimeMinutes";

    /// <summary>
    /// The console page a set-password link opens (FDW-941); the token follows as <c>#token=</c>.
    /// DataType: String. Required.
    /// </summary>
    /// <remarks>
    /// Per environment: it names the console that serves this API. The token goes in the fragment so it
    /// never reaches a server log or a Referer header.
    /// </remarks>
    public const string PasswordLinkUrl = "PasswordLinkUrl";

    /// <summary>
    /// The notification channel a set-password link is emailed through (FDW-941).
    /// DataType: String.
    /// </summary>
    /// <remarks>
    /// An email channel, because the recipient is the user's email address. Not set: a link is
    /// still created and returned to share, no email is sent, and the answer gives the reason.
    /// </remarks>
    public const string PasswordLinkNotificationChannel = "PasswordLinkNotificationChannel";

    /// <summary>
    /// Maximum number of concurrent queries allowed per tenant.
    /// DataType: Int32. Default: 10. Min: 1. Max: 100.
    /// </summary>
    public const string MaxConcurrentQueries = "MaxConcurrentQueries";

    /// <summary>
    /// The most pipeline runs in flight on the whole ETL host at once (FDW-3085). DataType: Int32. Must be positive.
    /// </summary>
    /// <remarks>
    /// Required: a run fails to start when the setting is absent or not positive, and no limit is assumed. It is read at server level; a
    /// tenant's own cap is <see cref="MaxConcurrentPipelineRunsPerTenant"/>.
    /// </remarks>
    public const string MaxConcurrentPipelineRunsPerServer = "MaxConcurrentPipelineRunsPerServer";

    /// <summary>
    /// The most pipeline runs in flight for one tenant at once (FDW-3085). DataType: Int32. Must be positive.
    /// </summary>
    /// <remarks>
    /// Required, and resolved server, then tenant, so a tenant can raise or lower it for itself. A tenant never gets more runs in flight
    /// than <see cref="MaxConcurrentPipelineRunsPerServer"/> allows the host.
    /// </remarks>
    public const string MaxConcurrentPipelineRunsPerTenant = "MaxConcurrentPipelineRunsPerTenant";

    /// <summary>
    /// The most pipeline triggers the ETL host holds before it starts them (FDW-3155). DataType: Int32. Must be positive.
    /// </summary>
    /// <remarks>
    /// Required: the host does not start when the setting is absent or not positive, and no number is assumed. It is read once, at host
    /// start, for the host; a change takes effect at the next start. A trigger that arrives while the host holds that many is dropped.
    /// </remarks>
    public const string MaxQueuedPipelineTriggers = "MaxQueuedPipelineTriggers";

    /// <summary>
    /// The most seconds an Interactive pipeline may state as its time limit (FDW-6141). DataType: Int32. Must be positive.
    /// </summary>
    /// <remarks>
    /// Required: an at-once run is refused when the setting is absent or not positive, and no ceiling is assumed. A pipeline that states more is refused, never run with a
    /// lower limit. Resolved for the run's tenant, then the server.
    /// </remarks>
    public const string InteractiveMaxRunSecondsCeiling = "InteractiveMaxRunSecondsCeiling";

    /// <summary>
    /// The most steps an Interactive pipeline may state as its step limit (FDW-6141). DataType: Int32. Must be positive.
    /// </summary>
    /// <remarks>Required, as <see cref="InteractiveMaxRunSecondsCeiling"/> is.</remarks>
    public const string InteractiveMaxStepsCeiling = "InteractiveMaxStepsCeiling";

    /// <summary>
    /// The most levels a pipeline's components that hold other components (a container, a loop, a kind another package makes that holds components) may nest (FDW-6134).
    /// DataType: Int32. Must be positive.
    /// </summary>
    /// <remarks>
    /// Required by a save of a graph that has such a component: a graph nested deeper is refused, and when the setting is not set the save is refused naming it; no depth is assumed.
    /// Resolved for the caller's tenant, then the server.
    /// </remarks>
    public const string MaxContainerDepth = "MaxContainerDepth";

    /// <summary>
    /// The most pipeline runs one run may chain: a run, the pipeline it starts, the pipeline that one starts, and so on, the first included (FDW-6135). DataType: Int32. Must be positive.
    /// </summary>
    /// <remarks>
    /// Required by a start under another run: when the setting is not set the start is refused naming it, and when the chain would be longer the start is refused. No limit is assumed.
    /// Resolved for the run's tenant, then the server.
    /// </remarks>
    public const string MaxPipelineChainDepth = "MaxPipelineChainDepth";

    /// <summary>
    /// How often the console reads the run queue again while the queue tab is open, in seconds (FDW-3382). DataType: Int32. Must be positive.
    /// </summary>
    /// <remarks>
    /// Not set or not positive: the run queue answers no refresh interval and the tab does not read again
    /// by itself (its Read again button still works). A tenant may set its own value; the answer carries the value that applies to the caller.
    /// </remarks>
    public const string LiveViewRefreshSeconds = "LiveViewRefreshSeconds";

    /// <summary>
    /// The most pipelines one line of the lineage groups names (FDW-3824). DataType: Int32. Must be positive.
    /// </summary>
    /// <remarks>
    /// Required: <c>GET /lineage/groups</c> fails when it resolves to nothing positive, so an absent setting never reads as no limit. A line
    /// always says how many pipelines run along it; this only limits how many it names. It resolves server, then tenant, so a tenant can raise or lower it.
    /// </remarks>
    public const string LineageLinePipelines = "LineageLinePipelines";

    /// <summary>
    /// How many hours a completed run of a pipeline that writes a data set counts as recent (FDW-4488). DataType: Int32. Must be positive.
    /// </summary>
    /// <remarks>
    /// Required, with no number assumed: the status of a data set in a list fails (DATASETS-90003) when it resolves to nothing positive. A data set whose writers have
    /// completed a run inside the window is Current; one with writers and no completed run inside it is Idle. It resolves server, then tenant, so a tenant can set its own.
    /// </remarks>
    public const string DataSetStatusWindowHours = "DataSetStatusWindowHours";

    /// <summary>
    /// The language tag the descriptions of today are written in (FDW-6120). DataType: String, a language tag such as <c>en-US</c>.
    /// </summary>
    /// <remarks>
    /// Required, with no language assumed: the descriptions service refuses a call that needs it (result code 61400, DescriptionLanguageNotStated) when it resolves to nothing. The text every
    /// owning domain copies into the descriptions table is stored under it, and a read or search that names no language uses it. It resolves server, then tenant, so a
    /// tenant can set its own. A second language is more rows, never a table change.
    /// </remarks>
    public const string DescriptionLanguage = "DescriptionLanguage";

    /// <summary>
    /// Who can answer a question left on a screen: a UI comment whose tag asks for an answer is also told to the holders of the permission mapped to the
    /// screen's route. DataType: String, a JSON array of <c>{ "routePrefix": "/documents", "permission": "document-setup:write" }</c>.
    /// </summary>
    /// <remarks>
    /// A prefix matches a route that is the prefix or continues it after a <c>/</c>, so <c>/data</c> does not match <c>/datasets</c>; the longest prefix that
    /// matches wins. A route no prefix matches has no answerers, and so does a deployment with no setting: the question is told to the comment readers only.
    /// A value that is not such a list (a blank prefix or permission, a prefix that does not start with <c>/</c>, a prefix stated twice) is a configuration
    /// failure, reported beside the saved question, never read as an empty list. It resolves server, then tenant, so a tenant can map its own screens.
    /// </remarks>
    public const string UiFeedbackQuestionAnswerers = "UiFeedbackQuestionAnswerers";

    /// <summary>
    /// Whether a host that serves no real-time hub relays its pipeline events to the host that does (FDW-3773). DataType: Boolean.
    /// </summary>
    /// <remarks>
    /// Not set: a host that serves no hub publishes no pipeline events and logs the missing setting once, and the list of the run queue is refused.
    /// False: the host publishes no pipeline events and logs it once. A host that serves the hub broadcasts
    /// through SignalR and does not read it to send an event. It is read each time an event is sent, so a change takes effect without a restart.
    /// </remarks>
    public const string PipelineEventRelayEnabled = "PipelineEventRelayEnabled";

    /// <summary>
    /// Whether an administrator of one tenant may enable a disabled connection that belongs to another tenant when they can see it (FDW-4459). DataType: Boolean.
    /// </summary>
    /// <remarks>
    /// A server row states it for the server. Where there is none, the value <c>CrossTenantChangeOption</c> declares applies (true), which a host overrides at registration.
    /// A refused enable answers a failure that names this setting.
    /// </remarks>
    public const string CrossTenantConnectionEnable = Fdw.Services.Multitenancy.Abstractions.CrossTenantChangeOption.ConnectionEnable;

    /// <summary>
    /// Whether an administrator of one tenant may change a data store that belongs to another tenant when they can see it (FDW-4459). DataType: Boolean.
    /// </summary>
    /// <remarks>
    /// A server row states it for the server. Where there is none, the value <c>CrossTenantChangeOption</c> declares applies (false), which a host overrides at registration.
    /// A refused write answers a failure that names this setting.
    /// </remarks>
    public const string CrossTenantDataStoreWrite = Fdw.Services.Multitenancy.Abstractions.CrossTenantChangeOption.DataStoreWrite;

    /// <summary>
    /// What happens when someone who is no member of the workspace that owns a data store path or container, and whom that workspace's write rule
    /// admits (a holder of <c>workspaces:write</c>), writes it or releases its owner (FDW-7990). DataType: String; one of <c>Record</c>,
    /// <c>Allow</c> or <c>Refuse</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>Record</c>: the write is made and recorded in the administrative audit; where the record cannot be kept, the write is not made.
    /// <c>Allow</c>: the write is made and nothing records it. <c>Refuse</c>: the write is refused with a message that states this setting; only
    /// members of the owner, and a platform administrator holding <c>datastores:override-owner</c>, write the item. A member's write, the
    /// platform administrator's override (always recorded) and a path or container nobody owns are not governed by it. Neither is a change of the
    /// owning workspace itself (its members, detaching a resource, archiving it), which that workspace's own write rule decides alone.
    /// </para>
    /// <para>
    /// Read for the owning workspace's tenant: the tenant's value (<c>PATCH /tenants/{TenantId}/settings/DataStoreOwnerNonMemberWrite</c>) wins
    /// over the platform's (<c>PATCH /platform/settings/DataStoreOwnerNonMemberWrite</c>) unless the platform locked it; a tenant can set one
    /// only once the platform defines the setting. An organization's value is not read. Where the platform sets none, the value
    /// <c>DataStoreOwnerWriteOption</c> declares applies (<c>Record</c>), which a host overrides at registration. A read that fails, or a value
    /// that is none of the three, fails the write.
    /// </para>
    /// </remarks>
    public const string DataStoreOwnerNonMemberWrite = "DataStoreOwnerNonMemberWrite";

    /// <summary>The types of item a tenant's workspaces may hold: item type names, separated by commas.</summary>
    /// <remarks>
    /// Read for the workspace's tenant when a workspace is made and when an item type is put on what one holds: the tenant's value wins over the platform's unless the
    /// platform locked it. Not set, there is no limit. A workspace that already holds a type keeps it when the limit is set later. A read that fails refuses the change.
    /// </remarks>
    public const string WorkspaceItemTypeLimit = "WorkspaceItemTypeLimit";

    /// <summary>
    /// How far a domain list's search reaches into descriptions (FDW-8143). DataType: String, one of <c>Names</c> (names only), <c>Own</c> (names and
    /// the thing's own description) or <c>Everything</c> (names, the thing's own description and the descriptions of what it contains).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Not set: the value the descriptions service type declares applies (<c>Everything</c>), which a host overrides at registration. A read of it that fails,
    /// or a value that is none of the three, fails the search.
    /// </para>
    /// <para>
    /// Read for the caller's tenant: the tenant's value wins over the server's unless the server locked it. No seed states it, so a database holds no record
    /// of it: <c>PATCH /platform/settings/DescriptionSearchReach</c> with <c>{ "value": "Names", "locked": false }</c>, by a platform administrator, creates the
    /// server's record, active, and later changes it (FDW-8356). A record that is not active is skipped by every reader (the declared value applies): the platform
    /// and tenant routes answer 409 (<c>SETTINGS-42902</c>) until <c>PATCH /settings/server/DescriptionSearchReach</c> states <c>isActive</c> true; a PATCH there
    /// that omits <c>isActive</c> keeps the stored flag. Until a record exists, <c>PATCH /tenants/{TenantId}/settings/DescriptionSearchReach</c> answers 404
    /// (<c>SETTINGS-32900</c>); after it, the tenant route states a tenant's own value and the platform route can lock the server's.
    /// </para>
    /// </remarks>
    public const string DescriptionSearchReach = "DescriptionSearchReach";

    /// <summary>
    /// The most characters a description may have, whatever it describes (FDW-8303). DataType: Int32. Zero or more; 0 means no limit.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Not set: the value the descriptions service type declares applies (0, no limit), which a host overrides at registration. A value that is not a whole number
    /// of 0 or more, set or declared, refuses every save of a description (result code 61403, DescriptionMaximumLengthInvalid): it is never read as no limit.
    /// </para>
    /// <para>
    /// Judged where a description is saved, which is the only place a description's length is limited: a longer text is refused (21409, DescriptionTextTooLong)
    /// and nothing of it is saved. A stored description is not judged again until it is written with a different text, name or owner name. Read for the caller's tenant.
    /// </para>
    /// </remarks>
    public const string DescriptionMaximumLength = "DescriptionMaximumLength";

    /// <summary>
    /// Whether a platform administrator may write and remove the description of a secret manager or a system-organization role that the system tenant owns
    /// (FDW-8411). DataType: Boolean.
    /// </summary>
    /// <remarks>
    /// Read at the platform level only: a tenant cannot state it. Not set: the value the descriptions service type declares applies (false), which a host
    /// overrides at registration. A value that is not true or false refuses the description write that asked (61404, SystemOwnedAdministrationInvalid); it is
    /// never read as false. When it allows it, such a write runs after the thing's own save, in a unit of its own with a system session stamped for the system
    /// tenant, so it is not atomic with the save: when it fails, the thing stays saved and the answer says its description was not (DESC-91403). Only the
    /// description rows are reached, only of those two kinds, only for a caller who holds the administrator role with the global-tenant claim, and every
    /// such write is logged (DESC-11910).
    /// </remarks>
    public const string SystemOwnedDescriptionAdministration = "SystemOwnedDescriptionAdministration";

    /// <summary>
    /// Whether a join run in memory ignores case when it matches text (FDW-8053). DataType: Boolean.
    /// </summary>
    /// <remarks>
    /// The platform states it for the server (<c>PATCH /platform/settings/InMemoryJoinIgnoresCase</c>); a tenant's or an organization's value is not read. Where the platform
    /// states none, the value <c>InMemoryJoinOption</c> declares applies (true), which a host overrides at registration. A read that fails, or a value that is not a boolean,
    /// fails the join.
    /// It governs the Federated data set's join, the Graph's merge join and lookup and a row reader's joins. A join a database runs follows that database's collation and is
    /// not changed by it; distinct, latest-by, grouping and filters are not joins and are not changed by it either.
    /// </remarks>
    public const string InMemoryJoinIgnoresCase = Fdw.Data.Abstractions.InMemoryJoinOption.InMemoryJoinIgnoresCase;

    /// <summary>
    /// Whether a pipeline run may use a table that is not a recorded container of its data store (FDW-7988). DataType: String, <c>Allowed</c> or <c>Refused</c>.
    /// </summary>
    /// <remarks>
    /// The server's row states it (<c>PATCH /platform/settings/UnrecordedContainersInRuns</c>, locked to keep tenants from stating their own), and a tenant's row
    /// states its own where the server has not locked it. Where no row states it, the value <c>UnrecordedContainerOption</c> declares applies (<c>Allowed</c>),
    /// which a host overrides at registration. Allowed, a run looks a table that is not recorded up on its store's connection when a step first needs it and holds
    /// it for that run only; Refused, a run uses recorded containers only, as before 1.7.0. A read that fails, or any other value, fails the run's start.
    /// Whether the connection can look a table up is the connection's own discovery choice: one set to None cannot, whatever this says.
    /// </remarks>
    public const string UnrecordedContainersInRuns = Fdw.Data.Abstractions.UnrecordedContainerOption.UnrecordedContainersInRuns;

    /// <summary>
    /// How often, in seconds, the ETL host publishes the components of the runs in flight (FDW-3778). DataType: Int32. Must be positive.
    /// </summary>
    /// <remarks>
    /// Not set or not positive: the host publishes no components and logs it once.
    /// It is read once, at host start; a change takes effect at the next start. A run's list is sent only when it changed since the last
    /// one sent.
    /// </remarks>
    public const string PipelineComponentsPublishSeconds = "PipelineComponentsPublishSeconds";

    /// <summary>
    /// How often, in seconds, a pipeline destination writes the rows it has committed to the run's record (FDW-4957). DataType: Int32. At least 0.
    /// </summary>
    /// <remarks>
    /// Not set: the default the graph pipeline type declares applies (<c>GraphPipelineType.CommittedReportSeconds</c>), which a host changes at
    /// registration. 0 writes after every commit. Whatever the interval, the first commit, a target emptied and the final figure are written at
    /// once. Read once at the start of each run.
    /// </remarks>
    public const string PipelineCommittedReportSeconds = "PipelineCommittedReportSeconds";

    /// <summary>
    /// How many keys that matched no row an update or delete destination's report carries (FDW-4988); 0 carries only the count.
    /// </summary>
    /// <remarks>
    /// Keys are values and may be private, so the sample is configuration. Not set: the default the graph pipeline type declares applies (10, overridable
    /// with ServiceTypeDefaults.Override before Register). Below 0 refuses the run. Read once at the start of each run.
    /// </remarks>
    public const string PipelineUnmatchedKeySample = "PipelineUnmatchedKeySample";

    /// <summary>
    /// How often, in seconds, the console reads the escalation alerts again while the alerts page is open (FDW-3863). DataType: Int32. Must be positive.
    /// </summary>
    /// <remarks>
    /// Not set, or not positive for the caller's scope: the list answers no interval and the page does not read again by itself. No number is assumed.
    /// </remarks>
    public const string EscalationAlertsRefreshSeconds = "EscalationAlertsRefreshSeconds";

    /// <summary>
    /// How often, in seconds, a host looks at its open escalation alerts and sends the levels that have fallen due (FDW-3863). DataType: Int32. Must be positive.
    /// </summary>
    /// <remarks>
    /// Read when the host starts. Not set or not positive: the escalation timer does not start, and the host logs it.
    /// </remarks>
    public const string EscalationAdvanceIntervalSeconds = "EscalationAdvanceIntervalSeconds";

    /// <summary>
    /// The notification priority an escalation level is sent with, the name of a notification priority such as Normal, High or Critical (FDW-3863). DataType: String.
    /// </summary>
    /// <remarks>
    /// Not set, or not the name of a priority: the level is not sent, the host logs the setting, and the next pass tries again. It is read for the alert's tenant.
    /// </remarks>
    public const string EscalationNotificationPriority = "EscalationNotificationPriority";

    /// <summary>
    /// How many times the ETL host starts the same pipeline run again after the host stopped while it ran (FDW-3236). DataType: Int32. Zero or more.
    /// </summary>
    /// <remarks>
    /// Not set or negative: the host starts no cut-off run again. It closes each, and the records under it, as Interrupted, with the setting in the reason (FDW-3787).
    /// Read when the host starts. Zero is a number someone sets and means a cut-off run is never started again.
    /// </remarks>
    public const string MaxPipelineRunRestarts = "MaxPipelineRunRestarts";

    /// <summary>
    /// How long the ETL host remembers the key of a scheduled fire, in seconds (FDW-4317). DataType: Int32. Must be positive.
    /// </summary>
    /// <remarks>
    /// Required, with no number assumed: while the setting is absent or not positive, a scheduled fire is refused naming it. A repeat of a fire within that time answers the run the
    /// first call started; a fire whose time is older than it is refused as expired. It must be longer than the scheduler's longest retry of one fire.
    /// </remarks>
    public const string PipelineTriggerKeyRetentionSeconds = "PipelineTriggerKeyRetentionSeconds";

    /// <summary>
    /// How long the ETL host keeps the pieces a run gave its person (FDW-6140), in seconds. Required, with no number assumed: while it is absent or not positive no piece is written. Older pieces are removed as the next step starts.
    /// </summary>
    public const string RunStreamRetentionSeconds = "RunStreamRetentionSeconds";

    /// <summary>
    /// How long a run grant is kept after it ended or was revoked, in seconds. DataType: Int32. While it is absent or not positive no grant is removed. Set it longer than the longest run: a run that still names a
    /// removed grant is told that the grant does not exist, not that it ended.
    /// </summary>
    public const string RunGrantRetentionSeconds = "RunGrantRetentionSeconds";

    /// <summary>The most pieces of a run one read of its stream answers (FDW-6140). Required, with no number assumed: while it is absent or not positive the stream is not read.</summary>
    public const string RunStreamPageSize = "RunStreamPageSize";

    /// <summary>
    /// How long a stopping ETL host lets the pipeline runs in flight go on before it stops them, in seconds (FDW-3786). DataType: Int32. Must be positive.
    /// </summary>
    /// <remarks>
    /// Required: the host does not start when the setting is absent or not positive, and no number is assumed. It is read once, at host start; a change
    /// takes effect at the next start. When the host is told to stop it takes no new runs, waits up to this time for the runs in flight to finish, then
    /// stops the rest and marks each Interrupted. The host's shutdown timeout is twice this time (the time to wait and as long again to close the records),
    /// and the service unit's stop timeout must be longer than that.
    /// </remarks>
    public const string PipelineStopGraceSeconds = "PipelineStopGraceSeconds";

    /// <summary>
    /// Seconds a stopped pipeline run waits for the runs it started to end (FDW-10512). Int32, positive, shorter than <see cref="PipelineStopGraceSeconds"/>. Unset: no wait, and an error is logged.
    /// </summary>
    public const string PipelineChildStopWaitSeconds = "PipelineChildStopWaitSeconds";

    /// <summary>
    /// How long, in seconds, the claim of a pipeline run is leased before it lapses unless its holder renews it (FDW-6629). DataType: Int32. Must be positive.
    /// </summary>
    /// <remarks>
    /// Required: the claim service refuses to build, naming the setting, when it is absent or not positive, and no number is assumed. It is the time on the database's clock the claim procedures
    /// give a row; a holder that stopped renewing loses its claim after it, and the engine is told which runs lapsed.
    /// </remarks>
    public const string PipelineRunClaimLeaseSeconds = "PipelineRunClaimLeaseSeconds";

    /// <summary>
    /// How often, in seconds, the holder of a claim renews it (FDW-6629). DataType: Int32. Must be positive and less than <see cref="PipelineRunClaimLeaseSeconds"/>.
    /// </summary>
    /// <remarks>Required, as <see cref="PipelineRunClaimLeaseSeconds"/> is. A renewal not shorter than the lease would let the claim lapse before it is renewed.</remarks>
    public const string PipelineRunClaimRenewalSeconds = "PipelineRunClaimRenewalSeconds";

    /// <summary>Seconds a slot copy is live before it starts the runs the other copy accepted and did not start (FDW-10331). Int32, positive. Unset: no takeover, and an error is logged.</summary>
    public const string PipelineRunSlotTakeoverSeconds = "PipelineRunSlotTakeoverSeconds";

    /// <summary>
    /// How often, in seconds, a run that is waiting for its claim asks again (FDW-6629). DataType: Int32. Must be positive.
    /// </summary>
    /// <remarks>Required, as <see cref="PipelineRunClaimLeaseSeconds"/> is. A release answers the runs it promotes, so a poll only finds a promotion the answer did not reach.</remarks>
    public const string PipelineRunClaimWaitingPollSeconds = "PipelineRunClaimWaitingPollSeconds";

    /// <summary>
    /// How long, in milliseconds, a call of a claim procedure waits for the claim lock before it fails (FDW-6629). DataType: Int32. Must be 0 or more.
    /// </summary>
    /// <remarks>Required, as <see cref="PipelineRunClaimLeaseSeconds"/> is. A call that does not get the lock in this time fails loudly; it never runs without it.</remarks>
    public const string PipelineRunClaimLockTimeoutMilliseconds = "PipelineRunClaimLockTimeoutMilliseconds";

    /// <summary>
    /// How often a host looks at its configuration databases to see whether one was dropped and created again, in seconds (FDW-3207).
    /// DataType: Int32. Must be positive.
    /// </summary>
    /// <remarks>
    /// Required: a host that registers the settings does not start when the setting is absent or not positive, and no number is assumed.
    /// It is read once, at host start, for the host; a change takes effect at the next start. When a look finds a database reset or
    /// out of reach, the host empties its result cache.
    /// </remarks>
    public const string ResetWatchIntervalSeconds = "ResetWatchIntervalSeconds";

    /// <summary>
    /// How often a host with a result cache looks at the configuration changes the other hosts published, in seconds (FDW-4782).
    /// DataType: Int32. Must be positive.
    /// </summary>
    /// <remarks>
    /// Optional: when it is not set, the interval the host declares at registration applies (the data gateway domain's
    /// <c>ConfigurationGatewayTypes.CacheChangePollInterval</c>). A number that is not positive stops a host that keeps a result cache
    /// from starting. It is read once, at host start, for the host; a change takes effect at the next start. A configuration write in
    /// another host is dropped from this host's cache within one interval.
    /// </remarks>
    public const string CacheChangePollIntervalSeconds = "CacheChangePollIntervalSeconds";

    /// <summary>
    /// Whether a configuration read that found nothing is kept in a host's result cache (FDW-9956).
    /// DataType: Boolean.
    /// </summary>
    /// <remarks>
    /// Optional: when it is not set, what the host declares at registration applies (the data gateway domain's
    /// <c>ConfigurationGatewayTypes.KeepEmptyReads</c>). It is read once, at host start, for the host; a change takes effect at the
    /// next start. A caller whose session context keeps no empty answer keeps none either way.
    /// </remarks>
    public const string KeepEmptyConfigurationReads = "KeepEmptyConfigurationReads";

    /// <summary>
    /// Maximum number of rows returned by data preview endpoints.
    /// DataType: Int32. Default: 1000. Min: 1. Max: 100000.
    /// </summary>
    public const string MaxPreviewRows = "MaxPreviewRows";

    /// <summary>
    /// Default timeout in milliseconds for data operations.
    /// DataType: Int32. Default: 30000. Min: 1000. Max: 600000.
    /// </summary>
    public const string DefaultTimeoutMs = "DefaultTimeoutMs";

    /// <summary>
    /// Whether data lineage tracking is enabled.
    /// DataType: Boolean. Default: true.
    /// </summary>
    public const string EnableLineageTracking = "EnableLineageTracking";

    /// <summary>
    /// Maximum number of retry attempts for transient failures.
    /// DataType: Int32. Default: 3. Min: 0. Max: 10.
    /// </summary>
    public const string MaxRetryAttempts = "MaxRetryAttempts";

    /// <summary>Human-readable system / instance name shown in the management UI.</summary>
    public const string SystemName = "SystemName";

    /// <summary>Default display timezone for the management UI.</summary>
    public const string Timezone = "Timezone";

    /// <summary>Default date-format pattern for the management UI.</summary>
    public const string DateFormat = "DateFormat";

    /// <summary>Idle session timeout, in minutes.</summary>
    public const string SessionTimeoutMinutes = "SessionTimeoutMinutes";

    /// <summary>
    /// The longest a server-side session lives from sign-in, in hours, however active it stays (FDW-903).
    /// </summary>
    public const string SessionAbsoluteLifetimeHours = "SessionAbsoluteLifetimeHours";

    /// <summary>
    /// Whether a token or a session is compared, after it is issued, with the endings of its user's sign-ins, so that a sign-in overtaken
    /// by an access change does not keep the old access (FDW-8503). DataType: Boolean.
    /// </summary>
    /// <remarks>
    /// A server row states it. Where there is none, the value <c>AccessRecheckOption</c> declares applies (true), which a host overrides at
    /// registration. A row that states neither true nor false, or cannot be read, fails the sign-in. A sign-in reads the row each time, from
    /// the configuration cache while the row exists.
    /// </remarks>
    public const string RecheckAccessAfterIssue = Fdw.Services.Authentication.Abstractions.Recheck.AccessRecheckOption.RecheckAccessAfterIssue;

    /// <summary>Whether two-factor authentication is required for all users.</summary>
    public const string Enable2FA = "Enable2FA";

    /// <summary>
    /// How many lists and objects the request of a WebMCP tool may nest (FDW-6143). DataType: Int32. Must be positive.
    /// </summary>
    /// <remarks>
    /// Required: a host that serves WebMCP stops when it is absent or not positive, because the depth a tool is described to is
    /// never assumed. A tool whose request nests deeper, or reaches itself, is refused when the host starts and is not offered to
    /// an agent. Read at host start.
    /// </remarks>
    public const string WebMcpToolSchemaMaxDepth = "WebMcpToolSchemaMaxDepth";

    /// <summary>Whether pipeline-failure notifications are enabled.</summary>
    public const string NotifyPipelineFailures = "NotifyPipelineFailures";

    /// <summary>Whether schedule-trigger notifications are enabled.</summary>
    public const string NotifyScheduleTriggers = "NotifyScheduleTriggers";

    /// <summary>Whether connection-issue notifications are enabled.</summary>
    public const string NotifyConnectionIssues = "NotifyConnectionIssues";

    /// <summary>Whether system-update notifications are enabled.</summary>
    public const string NotifySystemUpdates = "NotifySystemUpdates";

    /// <summary>
    /// The data store that holds the one options table the option-row routes read and write (FDW-5664). DataType: String.
    /// </summary>
    /// <remarks>Not set: every option-row route is refused with this setting in the message.</remarks>
    public const string DataOptionsDataStore = "DataOptionsDataStore";

    /// <summary>The path, in <see cref="DataOptionsDataStore"/>, of the options table (FDW-5664). DataType: String.</summary>
    /// <remarks>Not set: every option-row route is refused with this setting in the message.</remarks>
    public const string DataOptionsPath = "DataOptionsPath";

    /// <summary>The container that is the options table (FDW-5664). DataType: String.</summary>
    /// <remarks>Not set: every option-row route is refused with this setting in the message.</remarks>
    public const string DataOptionsContainer = "DataOptionsContainer";

    /// <summary>
    /// The data store that holds the data configuration rule tables (FDW-6345, FDW-6543). DataType: String. Not the one <see cref="DataOptionsDataStore"/> names: that is
    /// the option row service's own table, released before the rules, so the rule service has settings of its own.
    /// </summary>
    /// <remarks>Not set: every rule route is refused with this setting in the message.</remarks>
    public const string DataConfigurationRuleDataStore = "DataConfigurationRuleDataStore";

    /// <summary>The path, in <see cref="DataConfigurationRuleDataStore"/>, of the data configuration rule tables (FDW-6543). DataType: String.</summary>
    /// <remarks>Not set: every rule route is refused with this setting in the message.</remarks>
    public const string DataConfigurationRulePath = "DataConfigurationRulePath";

    /// <summary>The container that is the data configuration rule table (FDW-6543). DataType: String.</summary>
    /// <remarks>Not set: every rule route is refused with this setting in the message.</remarks>
    public const string DataConfigurationRuleContainer = "DataConfigurationRuleContainer";

    /// <summary>The container that is the data configuration rule value table, in the data store and path of <see cref="DataConfigurationRuleContainer"/> (FDW-6543). DataType: String.</summary>
    /// <remarks>Not set: every rule route is refused with this setting in the message.</remarks>
    public const string DataConfigurationRuleValueContainer = "DataConfigurationRuleValueContainer";

    /// <summary>
    /// How many organizations the data option owner picker reads in one page of the organization domain (FDW-6717). DataType: Int32.
    /// </summary>
    /// <remarks>Required, with no default, and at least one: while it is not set, the owner picker's organization list answers a refusal naming it. Nothing caps what it states.</remarks>
    public const string DataOptionOwnerReadSize = "DataOptionOwnerReadSize";

    /// <summary>
    /// How many organizations the tag owners list reads in one page of the organization domain (FDW-6737). DataType: Int32.
    /// </summary>
    /// <remarks>Required, with no default, and at least one: while it is not set, the tag owners list answers a refusal naming it. Nothing caps what it states.</remarks>
    public const string TagOwnerReadSize = "TagOwnerReadSize";

    /// <summary>
    /// Whether a caller acting in the global tenant without the global tenant claim, whose principal holds a membership in the global tenant,
    /// reaches every tenant's execution items, for reads and changes (FDW-8429). DataType: Boolean.
    /// </summary>
    /// <remarks>
    /// A server row states it for the server; only a platform administrator writes it. Where there is none, the value the operations service
    /// option declares applies (false), which a host overrides at registration. The system tenant stays out unless
    /// <see cref="GlobalCallerReachesSystemTenant"/> is on too.
    /// </remarks>
    public const string GlobalWorkloadReachesEveryTenant = "GlobalWorkloadReachesEveryTenant";

    /// <summary>Whether a run of the global tenant also reads the system tenant's execution items (FDW-8429). DataType: Boolean.</summary>
    /// <remarks>
    /// A server row states it for the server; only a platform administrator writes it. Where there is none, the value the operations service
    /// option declares applies (false), which a host overrides at registration. It widens reading only.
    /// </remarks>
    public const string GlobalRunReachesSystemTenant = "GlobalRunReachesSystemTenant";

    /// <summary>
    /// Whether a caller acting in the global tenant also reaches the system tenant's rows: execution items, the administrative audit,
    /// escalation alerts and UI feedback (FDW-8194). DataType: Boolean.
    /// </summary>
    /// <remarks>
    /// A server row states it for the server; only a platform administrator writes it. Where there is none, the value the operations service
    /// option declares applies (false), which a host overrides at registration: the system tenant's rows are for the system context.
    /// </remarks>
    public const string GlobalCallerReachesSystemTenant = "GlobalCallerReachesSystemTenant";

    /// <summary>
    /// Which tenant a person's manual trigger of a pipeline records its run in (FDW-8428): <c>Caller</c>, the tenant the person acts in, or <c>Pipeline</c>, the
    /// tenant the pipeline belongs to. DataType: String.
    /// </summary>
    /// <remarks>
    /// A server row states it for the server; only a platform administrator writes it. Where there is none, the value the operations service option declares applies
    /// (<c>Caller</c>), which a host overrides at registration. A value that is neither choice is a failure when it is read. It changes only the tenant the trigger
    /// states: the run's item is still recorded only in a tenant the caller may change, and the person's run is still judged in that tenant.
    /// </remarks>
    public const string ManualTriggerRecordsTenantOf = "ManualTriggerRecordsTenantOf";

    /// <summary>
    /// The addresses the host may call when a caller states where an Http connection, a webhook, a token request, a Teams message or an e-mail server goes (FDW-9221, FDW-9245). DataType: String.
    /// </summary>
    /// <remarks>
    /// A list of entries separated by commas, each <c>scheme://host:port</c> with the port stated and the scheme the call uses (http, https, smtp), for example
    /// <c>https://site.api.espn.com:443</c> or <c>http://127.0.0.1:5060</c>. An entry states one address, or is <c>*</c>, which allows every address,
    /// internal ones included (FDW-9896); no entry states a class of addresses ("loopback", a range). A server row states it for the server and only a platform administrator writes it; no tenant or role value is read.
    /// Not set, or an empty list: the host calls no address a caller states, and the refusal is the coded
    /// <c>OutboundAddressNotAllowed</c>. A name that is listed is allowed whatever it resolves to; a name that is not listed is refused even when it
    /// resolves to an address inside the host's network.
    /// </remarks>
    public const string AllowedOutboundAddresses = "AllowedOutboundAddresses";

    /// <summary>
    /// The domains the host may send a message to when a caller states the recipient (FDW-9245). DataType: String.
    /// </summary>
    /// <remarks>
    /// A list of domain names separated by commas, for example <c>example.com,corp.example.org</c>. An entry states one domain exactly: no entry
    /// states a class of domains (a wildcard, a subdomain of a listed one). A recipient is an address of the form local-part@domain and is allowed
    /// when its domain is listed, whatever case it is written in. A server row states it for the server and only a platform administrator writes it;
    /// no tenant or role value is read. Not set, or an empty list: the host sends to no recipient a caller states, and the refusal is the coded
    /// <c>RecipientDomainNotAllowed</c>.
    /// </remarks>
    public const string AllowedRecipientDomains = "AllowedRecipientDomains";

    private static readonly Dictionary<string, SettingDefinition> KnownSettings =
        new Dictionary<string, SettingDefinition>(StringComparer.OrdinalIgnoreCase)
        {
            [MaxPaginationSize] = new("Int32", "The largest page a paginated list endpoint returns.") { Required = true },
            [GlobalWorkloadReachesEveryTenant] = new("Boolean", "Whether a global tenant token without the global tenant claim, whose principal is a global member, reaches every tenant's execution items. Not set: the value the host or the service type declares applies (false).") { PlatformAdministratorOnly = true },
            [GlobalRunReachesSystemTenant] = new("Boolean", "Whether a run of the global tenant also reads the system tenant's execution items. Not set: the value the host or the service type declares applies (false).") { PlatformAdministratorOnly = true },
            [ManualTriggerRecordsTenantOf] = new("String", "Which tenant a person's manual trigger of a pipeline records its run in: Caller (the tenant the person acts in) or Pipeline (the tenant the pipeline belongs to). Not set: the value the host or the service type declares applies (Caller).") { PlatformAdministratorOnly = true, AllowedValues = [.. RunTenantChoices.All().Select(choice => choice.Name).Order(StringComparer.Ordinal)] },
            [AllowedOutboundAddresses] = new("String", "The addresses the host may call when a caller states where an Http connection, a webhook, a token request, a Teams message or an e-mail server goes: scheme://host:port entries (http, https or smtp) separated by commas, each stating one address, or * to allow every address, internal ones included. Not set: no address a caller states is allowed.") { PlatformAdministratorOnly = true },
            [AllowedRecipientDomains] = new("String", "The domains the host may send a message to when a caller states the recipient: domain names separated by commas, each stating one domain exactly. Not set: no recipient a caller states is allowed.") { PlatformAdministratorOnly = true },
            [GlobalCallerReachesSystemTenant] = new("Boolean", "Whether a caller acting in the global tenant also reaches the system tenant's rows. Not set: the value the host or the service type declares applies (false).") { PlatformAdministratorOnly = true },
            [DataOptionsDataStore] = new("String", "The data store holding the options table the option-row routes read and write. Not set: every option-row route refuses and names this setting."),
            [DataOptionsPath] = new("String", "The path of the options table in its data store. Not set: every option-row route refuses and names this setting."),
            [DataOptionsContainer] = new("String", "The container that is the options table. Not set: every option-row route refuses and names this setting."),
            [DataConfigurationRuleDataStore] = new("String", "The data store holding the data configuration rule tables. Not set: every rule route refuses and names this setting."),
            [DataConfigurationRulePath] = new("String", "The path of the data configuration rule tables in their data store. Not set: every rule route refuses and names this setting."),
            [DataConfigurationRuleContainer] = new("String", "The container that is the data configuration rule table. Not set: every rule route refuses and names this setting."),
            [DataConfigurationRuleValueContainer] = new("String", "The container that is the data configuration rule value table, in the data store and path of the rule table. Not set: every rule route refuses and names this setting."),
            [DataOptionOwnerReadSize] = new("Int32", "How many organizations the data option owner picker reads in one page of the organization domain. Not set, or below one: the owner picker's organization list refuses and names this setting.") { Required = true },
            [TagOwnerReadSize] = new("Int32", "How many organizations the tag owners list reads in one page of the organization domain. Not set, or below one: the tag owners list refuses and names this setting.") { Required = true },
            [DefaultPaginationSize] = new("Int32", "The page a paginated list endpoint returns when the request names no take.") { Required = true },
            [ApiKeyMaxPaginationSize] = new("Int32", "The largest page a caller authenticated with an API key may ask for; 0 means no limit.") { Required = true },
            [ApiKeyDefaultPaginationSize] = new("Int32", "The page a caller authenticated with an API key gets when the request names no take; 0 means no limit, every row is returned.") { Required = true },
            [MaxCalculatedFilterRows] = new("Int32", "The most rows a data query may read to filter or sort on a calculated field in memory.") { Required = true },
            [MaxCalculationResults] = new("Int32", "The most results one calculation array may define.") { Required = true },
            [MaxCalculationNodes] = new("Int32", "The most nodes one calculation array may have across all its formulas.") { Required = true },
            [MaxCalculationDepth] = new("Int32", "The deepest nesting one formula of a calculation array may have.") { Required = true },
            [MaxSetOutputRows] = new("Int32", "The most rows one table output of a calculation set may hold.") { Required = true },
            [MaxSetLookupRows] = new("Int32", "The most rows a lookup table of a calculation set may hold.") { Required = true },
            [ConnectionCredentialSecretManager] = new("String", "The secret manager connection credentials are stored in.") { Required = true },
            [PasswordLinkLifetimeMinutes] = new("Int32", "How long a set-password link works after an administrator creates it, in minutes.") { Required = true },
            [PasswordLinkUrl] = new("String", "The console page a set-password link opens; the token follows as #token=.") { Required = true },
            [PasswordLinkNotificationChannel] = new("String", "The notification channel a set-password link is emailed through."),
            [MaxConcurrentQueries] = new("Int32", "Maximum number of concurrent queries allowed per tenant."),
            [MaxConcurrentPipelineRunsPerServer] = new("Int32", "The most pipeline runs in flight on the whole ETL host at once.") { Required = true },
            [MaxConcurrentPipelineRunsPerTenant] = new("Int32", "The most pipeline runs in flight for one tenant at once; a tenant may override the server's value.") { Required = true },
            [MaxQueuedPipelineTriggers] = new("Int32", "The most pipeline triggers the ETL host holds before it starts them; a trigger past that is dropped. Read at host start.") { Required = true },
            [InteractiveMaxRunSecondsCeiling] = new("Int32", "The most seconds an Interactive pipeline may state as its time limit; a pipeline that states more is refused, and the run is never started with a lower limit. Not set: an at-once run is refused and names this setting.") { Required = true },
            [InteractiveMaxStepsCeiling] = new("Int32", "The most steps an Interactive pipeline may state as its step limit; a pipeline that states more is refused, and the run is never started with a lower limit. Not set: an at-once run is refused and names this setting.") { Required = true },
            [MaxPipelineChainDepth] = new("Int32", "The most pipeline runs one run may chain, the first included: a run, the pipeline it starts, the pipeline that one starts, and so on; a start that would make the chain longer is refused. Not set: a start under another run is refused and names this setting.") { Required = true },
            [MaxContainerDepth] = new("Int32", "The most levels a pipeline's components that hold other components (containers, loops) may nest; a graph nested deeper is refused when it is saved. Not set: a save of a graph that nests components is refused and names this setting.") { Required = true },
            [LineageLinePipelines] = new("Int32", "The most pipelines one line of the lineage groups names; the line still counts all of them.") { Required = true },
            [DataSetStatusWindowHours] = new("Int32", "How many hours a completed run of a pipeline that writes a data set counts as recent: inside it the data set is Current, outside it Idle. Not set: the data set list stops and names this setting.") { Required = true },
            [DescriptionLanguage] = new("String", "The language tag the descriptions of today are written in, such as en-US. The text copied into the descriptions table is stored under it, and a read or search that names no language uses it. Not set: the descriptions service refuses the call and names this setting.") { Required = true },
            [UiFeedbackQuestionAnswerers] = new("String", "Who can answer a question left on a screen: a JSON array of { routePrefix, permission }; the longest prefix that matches the route wins, and the permission's holders are told of the question and may open and answer it. Not set, or no prefix matches: only the comment readers are told."),
            [LiveViewRefreshSeconds] =new("Int32", "How often, in seconds, the console reads the run queue again while the queue tab is open. Not set: the tab does not read again by itself."),
            [PipelineEventRelayEnabled] = new("Boolean", "Whether a host that serves no real-time hub relays its pipeline events to the host that does."),
            [InMemoryJoinIgnoresCase] = new("Boolean", "Whether a join FDW runs in memory (a Federated data set, a Graph merge join or lookup, a file connection) ignores case when it matches text. A join a database runs follows the database's collation and is not changed by this. Not set: the value the host or the framework declares (it ignores case)."),
            [UnrecordedContainersInRuns] = new("String", "Whether a pipeline run may use a table that is not a recorded container of its data store: Allowed (the run looks it up on the store's connection when a step first needs it, and holds it for that run only) or Refused (recorded containers only). A tenant may state its own value unless the server locks it. Not set: the value the host or the framework declares applies (Allowed). Any other value fails the run's start."),
            [CrossTenantConnectionEnable] = new("Boolean", "Whether an administrator of one tenant may enable a disabled connection that belongs to another tenant when they can see it. Not set: the value the host or the service type declares applies."),
            [CrossTenantDataStoreWrite] = new("Boolean", "Whether an administrator of one tenant may change a data store that belongs to another tenant when they can see it. Not set: the value the host or the service type declares applies."),
            [DataStoreOwnerNonMemberWrite] = new("String", "What happens when someone who is no member of the workspace that owns a data store path or container, but may change any workspace, writes it: Record (made and recorded in the administrative audit), Allow (made, not recorded) or Refuse (only members and the platform administrator's override). Not set: the value the host or the service declares applies (Record)."),
            [WorkspaceItemTypeLimit] = new("String", "The types of item the workspaces of a tenant may hold: item type names separated by commas, such as DataSet,Pipeline. Read when a workspace is made and when a type is added to one; a workspace that already holds another type keeps it. Not set: no limit."),
            [DescriptionSearchReach] = new("String", "How far a domain list's search reaches into descriptions: Names (names only), Own (names and the thing's own description) or Everything (names, the thing's own description and the descriptions of what it contains). Not set: the value the host or the service type declares applies (Everything). Any other value fails the search."),
            [DescriptionMaximumLength] = new("Int32", "The most characters a description may have; 0 means no limit. Not set: the value the host or the descriptions service type declares applies (0). A value that is not a whole number of 0 or more refuses every save of a description."),
            [SystemOwnedDescriptionAdministration] = new("Boolean", "Whether a platform administrator may write and remove the descriptions of the secret managers and the system organization's roles that the system tenant owns. Read at the platform level only. Not set: the value the host or the descriptions service type declares applies (false). A value that is not true or false refuses the description write that asked."),
            [EscalationAlertsRefreshSeconds] = new("Int32", "How often, in seconds, the console reads the escalation alerts again while the alerts page is open. Not set: the page does not read again by itself."),
            [EscalationAdvanceIntervalSeconds] = new("Int32", "How often, in seconds, the host looks at its open escalation alerts and sends the levels that have fallen due. Not set: the host does not start the escalation timer and says so."),
            [EscalationNotificationPriority] = new("String", "The notification priority an escalation level is sent with: the name of a notification priority such as Normal, High or Critical. Not set, or naming no priority: the level is not sent, and the next pass tries again."),
            [PipelineStopGraceSeconds] = new("Int32", "How long, in seconds, a stopping ETL host lets the pipeline runs in flight go on before it stops them and marks each Interrupted. Not set or not positive: the host does not start. Read at host start. The service unit's stop timeout must be longer than twice this.") { Required = true },
            [PipelineChildStopWaitSeconds] = new("Int32", "How long, in seconds, a pipeline run that is cancelled, times out or is stopped waits for the runs it started to end before it ends without them; shorter than PipelineStopGraceSeconds. Not set or not positive: the run does not wait, and the host says so."),
            [PipelineRunClaimLeaseSeconds] = new("Int32", "How long, in seconds, the claim of a pipeline run is leased before it lapses unless its holder renews it. Not set or not positive: the claim service does not start.") { Required = true },
            [PipelineRunClaimRenewalSeconds] = new("Int32", "How often, in seconds, the holder of a pipeline run's claim renews it; less than the lease. Not set or not usable: the claim service does not start.") { Required = true },
            [PipelineRunSlotTakeoverSeconds] = new("Int32", "How long, in seconds, a copy of an A/B slot app is live before it takes over the pipeline runs the other copy accepted and did not start; longer than a swap takes to bring its databases up to date. Not set or not positive: no run is taken over, and the host says so."),
            [PipelineRunClaimWaitingPollSeconds] = new("Int32", "How often, in seconds, a pipeline run that waits for its claim asks again. Not set or not positive: the claim service does not start.") { Required = true },
            [PipelineRunClaimLockTimeoutMilliseconds] = new("Int32", "How long, in milliseconds, a call of a claim procedure waits for the claim lock before it fails. Not set or negative: the claim service does not start.") { Required = true },
            [RunStreamRetentionSeconds] = new("Int32", "How long the ETL host keeps the pieces a run gave the person it is for, in seconds. Older pieces are removed as the next step starts. Required: a piece is not written while it is not set.") { Required = true },
            [RunGrantRetentionSeconds] = new("Int32", "How long a run grant and its permissions are kept after the grant ended or was revoked, in seconds; longer than the longest run. A grant that a schedule, or an answer request still waiting, names is kept however old it is. Not set or not positive: no grant is removed."),
            [RunStreamPageSize] = new("Int32", "The most pieces of a run one read of its stream answers; a client that asks fewer gets fewer and asks again from the last sequence it received. Required: the stream is not read while it is not set.") { Required = true },
            [PipelineTriggerKeyRetentionSeconds] = new("Int32", "How long the ETL host remembers the key of a scheduled fire, in seconds. A retry of the same fire within that time gets the run the first call started instead of a second run; a fire older than it is refused as expired. Required: a scheduled fire is refused while it is not set.") { Required = true },
            [MaxPipelineRunRestarts] = new("Int32", "How many times the ETL host starts the same pipeline run again after the host stopped while it ran. Not set: a cut-off run is left Interrupted and not started again; 0 does the same. Read at host start; when it cannot be read then, the cut-off runs are left as they are and it is read again every PipelineRunClaimRenewalSeconds."),
            [PipelineComponentsPublishSeconds] = new("Int32", "How often, in seconds, the ETL host publishes the components of the runs in flight; read at host start."),
            [PipelineUnmatchedKeySample] = new("Int32", "How many keys that matched no row an update or delete destination's report carries; 0 carries only the count. Not set: the default the graph pipeline type declares applies. Read at the start of each run."),
            [PipelineCommittedReportSeconds] = new("Int32", "How often, in seconds, a pipeline destination writes the rows it has committed to the run's record; 0 writes after every commit. The first commit, a target emptied and the final figure are always written at once. Not set: the default the graph pipeline type declares applies. Read at the start of each run."),
            [ResetWatchIntervalSeconds] = new("Int32", "How often, in seconds, a host looks at its configuration databases to see whether one was reset; the host then empties its result cache. Read at host start.") { Required = true },
            [CacheChangePollIntervalSeconds] = new("Int32", "How often, in seconds, a host with a result cache looks at the configuration changes the other hosts published, and drops them from its cache. Not set: the interval the host declares applies. Not positive: a host with a cache does not start. Read at host start."),
            [KeepEmptyConfigurationReads] = new("Boolean", "Whether a host keeps a configuration read that found nothing in its result cache. Not set: what the host declares applies (kept). Read at host start."),
            [WebMcpToolSchemaMaxDepth] = new("Int32", "How many lists and objects the request of a WebMCP tool may nest. A tool whose request nests deeper, or reaches itself, is not offered to agents. Required: a host that serves WebMCP does not start without it. Read at host start.") { Required = true },
            [MaxPreviewRows] = new("Int32", "Maximum number of rows returned by data preview endpoints."),
            [DefaultTimeoutMs] = new("Int32", "Default timeout in milliseconds for data operations."),
            [EnableLineageTracking] = new("Boolean", "Whether data lineage tracking is enabled."),
            [MaxRetryAttempts] = new("Int32", "Maximum number of retry attempts for transient failures."),
            [SystemName] = new("String", "Human-readable system / instance name shown in the management UI."),
            [Timezone] = new("String", "Default display timezone for the management UI."),
            [DateFormat] = new("String", "Default date-format pattern for the management UI."),
            [SessionTimeoutMinutes] = new("Int32", "Idle session timeout, in minutes."),
            [SessionAbsoluteLifetimeHours] = new("Int32", "Longest a server-side session lives from sign-in, in hours, however active it stays."),
            [RecheckAccessAfterIssue] = new("Boolean", "Whether a token or a session is compared, after it is issued, with the endings of its user's sign-ins, so a sign-in overtaken by an access change does not keep the old access. Not set: the value the host or the service type declares applies (true).") { PlatformAdministratorOnly = true },
            [Enable2FA] = new("Boolean", "Whether two-factor authentication is required for all users."),
            [NotifyPipelineFailures] = new("Boolean", "Whether pipeline-failure notifications are enabled."),
            [NotifyScheduleTriggers] = new("Boolean", "Whether schedule-trigger notifications are enabled."),
            [NotifyConnectionIssues] = new("Boolean", "Whether connection-issue notifications are enabled."),
            [NotifySystemUpdates] = new("Boolean", "Whether system-update notifications are enabled."),
        };

    /// <summary>
    /// Attempts to resolve a well-known server setting definition by name.
    /// Returns <c>false</c> for names that are not part of the platform registry.
    /// </summary>
    /// <remarks>
    /// The registry is the settings listed above and the rate limit settings of every policy in
    /// <c>RateLimitPolicies</c> (<c>RateLimit.{policy}.{field}</c>, FDW-1945), which are made from that collection rather than
    /// listed.
    /// </remarks>
    public static bool TryGet(string name, out SettingDefinition definition)
        => KnownSettings.TryGetValue(name, out definition!) || RateLimitSettingDefinitions.TryGet(name, out definition) ||
           DefaultValueSettings.TryGet(name, out definition);
}
