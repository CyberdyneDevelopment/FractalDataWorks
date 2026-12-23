using System.Text.RegularExpressions;

namespace Fdw.Services.Data.Abstractions.Tests.Steps;

/// <summary>
/// The scan of the public source folder for the gateway of the host's own services (FDW-10434). That gateway checks no caller on a store the host declares, so only
/// services that check the caller's tenant themselves ask for it, and no value from a request, a data set or a pipeline can become a gateway's name.
/// </summary>
internal static partial class GatewayNameScan
{
    public const string UserReason = "a service reaches the host's own stores through DataGatewayNames.HostServices only when it checks the caller's tenant first; add it to the list with a test in which a person of another tenant is refused";

    public const string NameReason = "a data gateway is asked for by a constant, never by a name a caller can choose";

    // Each checks the caller's tenant before it reads or writes.
    private static readonly string[] HostServiceUsers =
    [
        "data/Fdw.Services.Data/MainDataGatewayProvider.cs",
        "pipelines/Fdw.Operations/Execution/ExecutionTrackingService.cs",
        "pipelines/Fdw.Services.Etl/Execution/Answering/AnswerRequests.cs",
        "pipelines/Fdw.Services.Etl/Execution/PipelineRunOpening.cs",
        "pipelines/Fdw.Services.Etl/Execution/PipelineRunOutputs.cs",
        "pipelines/Fdw.Services.Etl/Execution/PipelineRunRecords.cs",
        "pipelines/Fdw.Services.Etl/Execution/PipelineStepClaims.cs",
        "pipelines/Fdw.Services.Etl/Execution/RunStream.cs",
        "pipelines/Fdw.Services.Etl/PipelineExecutionRegistration.cs",
        "pipelines/Fdw.Services.Pipelines.Endpoints/Endpoints/Pipelines/BulkPipelineStatusEndpointBase.cs",
        "pipelines/Fdw.Services.Pipelines.Endpoints/Endpoints/Pipelines/GetPipelineExecutionEndpointBase.cs",
        "pipelines/Fdw.Services.Pipelines.Endpoints/Endpoints/Pipelines/GetPipelineHistoryEndpointBase.cs",
        "pipelines/Fdw.Services.Pipelines.Endpoints/Endpoints/Pipelines/ListPipelineHistoryEndpointBase.cs",
    ];

    public static List<string> FilesThatAskForTheHostServicesGateway() =>
        CodeLines()
            .Where(line => HostServices().IsMatch(line.Text) && !HostServiceUsers.Contains(line.File, System.StringComparer.Ordinal))
            .Select(line => $"{line.File}: {line.Text.Trim()}")
            .ToList();

    public static List<string> GatewayNamesThatAreNotConstants() =>
        CodeLines()
            .SelectMany(line => AskedByName().Matches(line.Text).Where(asked => !ConstantName().IsMatch(asked.Groups["name"].Value)).Select(asked => $"{line.File}: {asked.Value}"))
            .ToList();

    // The type name of the gateway's mode counts as well: a cast would reach it without the name.
    [GeneratedRegex(@"DataGatewayNames\.HostServices|""HostServices""|\.ForHostServices\(", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex HostServices();

    [GeneratedRegex(@"([Gg]ateways|IDataGatewayProvider>\(\))\.ByName\((?<name>[^)]*)\)?", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex AskedByName();

    [GeneratedRegex(@"^(DataGatewayNames\.(Main|HostServices)|GatewayName)$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ConstantName();

    // The declaration of the name is the one place it is written as text.
    private static IEnumerable<(string File, string Text)> CodeLines()
    {
        var root = ConnectionNameScan.SourceRoot();
        return ConnectionNameScan.SourceFiles()
            .Select(file => (Path: file, File: Path.GetRelativePath(root, file).Replace('\\', '/')))
            .Where(file => !file.File.EndsWith("/DataGatewayNames.cs", System.StringComparison.Ordinal))
            .SelectMany(file => File.ReadLines(file.Path).Where(ConnectionNameScan.IsCode).Select(line => (file.File, line)));
    }
}
