using System.Text.RegularExpressions;

namespace Fdw.Services.Etl.Tests;

/// <summary>Every warning or error message of the run path has a client text, without a value or another component's text (FDW-11119).</summary>
public sealed class RunFailureClientTextGuardTests
{
    private static readonly string[] Folders = ["pipelines", "rowsources", "calculations", "scheduling"];

    // The reason of these is a sentence FDW itself writes for the caller.
    private static readonly string[] Authored =
    [
        "WaitEvaluationLog.Refused",
        "PipelineRunControlLog.RunEndedFailedForWaiter",
        "PipelineRunStartLog.OpenedRunQueueFull",
        "PipelineRunStartLog.OpenedRunStopped",
        "PipelineRunStartLog.RunNotTaken",
        "EtlGatewayLog.GlobalTenantRequired",
        "EtlGatewayLog.StoreNotResolved",
        "OrchestrationNodeConfigurationLog.ValidationFailed",
        "ProjectConfigurationLog.ValidationFailed",
        "ProjectConfigurationLog.PolicyElevationFailed",
    ];

    // The common failures of the connections and data that a run can end with.
    private static readonly string[] Listed =
    [
        "SqliteConnectionLog.DatabaseLocked",
        "SqliteConnectionLog.DatabaseReadOnly",
        "HttpPagingLog.PageBodyUnreadable",
        "HttpPagingLog.PageLargerThanAsked",
        "HttpPagingLog.NextPageRepeats",
        "HttpPagingLog.MaxPagesExceeded",
        "MsSqlConnectionLogger.SqlLoginFailed",
        "MsSqlConnectionLogger.SqlServerUnreachable",
        "MsSqlConnectionLogger.SqlConnectionNotEstablished",
        "MsSqlConnectionLogger.SqlDatabaseUnavailable",
        "MsSqlConnectionLogger.SqlDeadlock",
        "MsSqlConnectionLogger.SqlQueryTimeout",
        "MsSqlConnectionLogger.SqlLockTimeout",
        "ConnectionGrantsLog.ConnectionNotOpened",
        "DocumentStoreLog.ConnectionNotOpened",
        "DataNodeTreeLog.FieldNotFoundInContainer",
        "DataOperationLog.OperationNotStated",
        "ConfigurationContainerLookupLog.ContainerNotFound",
        "ConfigurationGatewayLog.ResolveContainerNotFoundInAnyPath",
        "ConfigurationGatewayLog.ResolveContainerStoreNotFound",
        "ConfigurationGatewayProviderLog.ConnectionSecretNotAvailable",
        "DataSetProviderLog.FieldNotFoundInDataSet",
        "SchemaInformationLog.ConnectionConfigNotFound",
        "UnrecordedContainerLog.PathNotRead",
    ];

    private static readonly string[] ListedFolders = ["connections", "data"];

    private static readonly Regex Hidden = new(@"\{(next|available|secretKeyName|secretManagerName|path)\}", RegexOptions.None, TimeSpan.FromSeconds(30));

    private static readonly Regex Declared = new(
        @"\[MessageLogging\(((?:(?!\[MessageLogging\().)*?)\)\]\s*(?:\[[^\n]*\]\s*)*(?:public|internal|private) static partial IGenericMessage (\w+)\(",
        RegexOptions.Singleline, TimeSpan.FromSeconds(30));

    private static readonly Regex Foreign = new(
        @"\{(error|errorMessage|exception|message|reason|detail|details|cause|value|values|sql|statement|commandText|text|valueText|expression|failure|errors|why|validationError|exMessage|violations|sample|found|context|declared|detail)(:[^}]*)?\}",
        RegexOptions.IgnoreCase, TimeSpan.FromSeconds(30));

    private static readonly Regex ClientText = new(@"ClientMessage\s*=\s*((?:""(?:[^""\\]|\\.)*""\s*\+?\s*)+)", RegexOptions.None, TimeSpan.FromSeconds(30));

    [Fact]
    public void EveryFailureOfARunHasAClientTextWithoutAValue()
    {
        var wrong = new List<string>();
        var looked = 0;

        foreach (var source in Sources(Folders))
        {
            var type = Regex.Match(source, @"partial class (\w+)", RegexOptions.None, TimeSpan.FromSeconds(30)).Groups[1].Value;
            foreach (System.Text.RegularExpressions.Match declared in Declared.Matches(source))
            {
                var attribute = declared.Groups[1].Value;
                if (!Regex.IsMatch(attribute, @"LogLevel\.(Error|Warning|Critical)", RegexOptions.None, TimeSpan.FromSeconds(30)))
                {
                    continue;
                }

                looked++;
                var client = ClientText.Match(attribute);
                if (!client.Success || (Foreign.IsMatch(client.Groups[1].Value) && !Authored.Contains($"{type}.{declared.Groups[2].Value}", StringComparer.Ordinal)))
                {
                    wrong.Add($"{type}.{declared.Groups[2].Value}");
                }
            }
        }

        looked.ShouldBeGreaterThan(0);
        wrong.ShouldBeEmpty();
    }

    [Fact]
    public void EveryListedFailureHasAClientTextWithoutAValue()
    {
        var right = new List<string>();

        foreach (var source in Sources(ListedFolders))
        {
            var type = Regex.Match(source, @"partial class (\w+)", RegexOptions.None, TimeSpan.FromSeconds(30)).Groups[1].Value;
            foreach (System.Text.RegularExpressions.Match declared in Declared.Matches(source))
            {
                var client = ClientText.Match(declared.Groups[1].Value);
                if (client.Success && !Foreign.IsMatch(client.Groups[1].Value) && !Hidden.IsMatch(client.Groups[1].Value))
                {
                    right.Add($"{type}.{declared.Groups[2].Value}");
                }
            }
        }

        Listed.Except(right, StringComparer.Ordinal).ShouldBeEmpty();
    }

    private static List<string> Sources(string[] folders)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null
            && !(File.Exists(Path.Combine(directory.FullName, "Directory.Build.props")) && Directory.Exists(Path.Combine(directory.FullName, "src"))))
        {
            directory = directory.Parent;
        }

        directory.ShouldNotBeNull("no folder above the test output holds Directory.Build.props and src");
        var separator = Path.DirectorySeparatorChar;
        return
        [
            .. folders
                .SelectMany(folder => Directory.EnumerateFiles(Path.Combine(directory.FullName, "src", folder), "*.cs", SearchOption.AllDirectories))
                .Where(path => !path.Contains($"{separator}obj{separator}", StringComparison.Ordinal) && !path.Contains($"{separator}bin{separator}", StringComparison.Ordinal))
                .Where(path => !path.Contains("Endpoints", StringComparison.Ordinal) || path.Contains("Fdw.Services.Etl", StringComparison.Ordinal))
                .Select(File.ReadAllText),
        ];
    }
}
