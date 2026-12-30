using System;
using System.Globalization;

namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>The inputs of a run, read from the environment. None has a default: a missing one stops the scenario and states the variable.</summary>
internal static class ScenarioHost
{
    internal const string AddressVariable = "FDW_SCENARIO_HOST";

    // The ETL host itself, for the intended-flow routes of an abstract pipeline: the API host forwards no such route (it has no proxy for them), FDW-8724.
    internal const string EtlAddressVariable = "FDW_SCENARIO_ETL_HOST";

    // An ETL host of the same configuration in the STANDBY role whose connection to its operational store (OpsDb) cannot sign in, and a pipeline that host holds, for FDW-8826. A standby
    // copy does no start work, so it starts; the sign-in of the configuration store works, so the person is known and the pipeline is read; only the run history's own store fails.
    internal const string EtlAddressNoSignInVariable = "FDW_SCENARIO_ETL_HOST_NO_SIGN_IN";

    // The address of a LIVE-role ETL host that the run started with its operational store unreachable (FDW-8827): it must not be listening.
    internal const string EtlAddressStoreDownVariable = "FDW_SCENARIO_ETL_HOST_STORE_DOWN";
    internal const string PipelineVariable = "FDW_SCENARIO_PIPELINE";

    internal const string TokenVariable = "FDW_SCENARIO_TOKEN";
    internal const string DataStoreVariable = "FDW_SCENARIO_DATASTORE";
    internal const string OrganizationVariable = "FDW_SCENARIO_ORGANIZATION";
    internal const string RunRoleVariable = "FDW_SCENARIO_RUN_ROLE";
    internal const string ChannelVariable = "FDW_SCENARIO_NOTIFICATION";
    internal const string WaitVariable = "FDW_SCENARIO_WAIT_SECONDS";
    internal const string PollVariable = "FDW_SCENARIO_POLL_SECONDS";
    internal const string SettleVariable = "FDW_SCENARIO_SETTLE_SECONDS";
    internal const string SettingsTokenVariable = "FDW_SCENARIO_TOKEN_SETTINGS";
    internal const string TenantAdminTokenVariable = "FDW_SCENARIO_TOKEN_TENANT_ADMIN";
    internal const string FileConnectionVariable = "FDW_SCENARIO_FILE_CONNECTION";
    internal const string FilePathVariable = "FDW_SCENARIO_FILE_PATH";

    // The most pipelines the cost scenario of FDW-8840 may add to the host to reach the size it measures; no default: a run states it.
    internal const string CostMaxAddedVariable = "FDW_SCENARIO_COST_MAX_ADDED";

    // A role the person of FDW_SCENARIO_TOKEN holds that carries datasets:read and datastores:read and not connections:read (FDW-8269).
    internal const string RoleWithoutConnectionsVariable = "FDW_SCENARIO_RUN_ROLE_WITHOUT_CONNECTIONS";

    // FDW-11040: two people of the first person's tenant who hold none of their run roles. The manager holds pipelines:read, pipelines:write and
    // workspaces:write; the writer holds pipelines:read and pipelines:write and manages no workspace.
    internal const string PipelineManagerTokenVariable = "FDW_SCENARIO_TOKEN_PIPELINE_MANAGER";
    internal const string PipelineWriterTokenVariable = "FDW_SCENARIO_TOKEN_PIPELINE_WRITER";

    // FDW-11040: a notification rule, an answer policy and a call that policy lists as NeedsPerson, for the kept answer.
    internal const string AskRuleVariable = "FDW_SCENARIO_ASK_RULE";
    internal const string AskPolicyVariable = "FDW_SCENARIO_ASK_POLICY";
    internal const string AskCallVariable = "FDW_SCENARIO_ASK_CALL";

    internal static string Required(string variable)
    {
        var value = Environment.GetEnvironmentVariable(variable);
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException($"The scenario run needs the environment variable {variable}, and it is not set. Nothing stands in for it.");
        }

        return value;
    }

    // The roles a run acts with, as the request field is a list: the names the variable gives, separated by commas, each one stated.
    internal static string[] Roles(string variable)
    {
        var roles = Required(variable).Split(',', StringSplitOptions.TrimEntries);
        return Array.Exists(roles, role => role.Length == 0)
            ? throw new InvalidOperationException($"The environment variable {variable} gives the roles separated by commas, and one of them is empty.")
            : roles;
    }

    internal static TimeSpan Seconds(string variable) =>
        int.TryParse(Required(variable), NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) && seconds > 0
            ? TimeSpan.FromSeconds(seconds)
            : throw new InvalidOperationException($"The environment variable {variable} is a whole number of seconds above 0.");
}
