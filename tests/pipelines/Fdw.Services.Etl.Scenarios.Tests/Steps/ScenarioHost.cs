using System;
using System.Globalization;

namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>The inputs of a run, read from the environment. None has a default: a missing one stops the scenario and states the variable.</summary>
internal static class ScenarioHost
{
    internal const string AddressVariable = "FDW_SCENARIO_HOST";

    // The ETL host itself, for the intended-flow routes of an abstract pipeline: the API host forwards no such route (it has no proxy for them), FDW-8724.
    internal const string EtlAddressVariable = "FDW_SCENARIO_ETL_HOST";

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

    // A role the person of FDW_SCENARIO_TOKEN holds that carries datasets:read and datastores:read and not connections:read (FDW-8269).
    internal const string RoleWithoutConnectionsVariable = "FDW_SCENARIO_RUN_ROLE_WITHOUT_CONNECTIONS";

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
