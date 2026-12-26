using System.Text.RegularExpressions;

namespace Fdw.Services.Data.Abstractions.Tests.Steps;

/// <summary>
/// The scan of the public source folder for the gateway of the host's own services (FDW-10434). That gateway checks no caller on a store the host declares, so only
/// services that check the caller's tenant themselves ask for it, and no value from a request, a data set or a pipeline can become a gateway's name.
/// </summary>
internal static partial class GatewayNameScan
{
    public const string UserReason = "a service reaches the host's own stores through DataGatewayNames.HostServices only when it checks the caller's tenant first; add it to the list with a test in which a person of another tenant is refused";

    public const string MainReason = "the main data gateway is refused on the platform's operational store, so only a class that reads a person's own data asks for it; a service on the platform's store asks for DataGatewayNames.HostServices";

    public const string NameReason = "a data gateway is asked for by a constant, never by a name a caller can choose";

    // Each checks the caller's tenant before it reads or writes.
    private static readonly string[] HostServiceUsers =
    [
        "data/Fdw.Services.Data/MainDataGatewayProvider.cs",
        "notifications/Fdw.Services.Messaging/AccessRequestService.cs",
        "notifications/Fdw.Services.Messaging/Alerts/AlertStore.cs",
        "notifications/Fdw.Services.Messaging/MessageService.cs",
        "notifications/Fdw.Services.Messaging/UiFeedback/UiFeedbackStore.cs",
        "observability/quality/Fdw.Services.Quality.Endpoints/Endpoints/Evaluations/GetEvaluationRunCountsEndpointBase.cs",
        "observability/quality/Fdw.Services.Quality.Endpoints/Endpoints/Evaluations/ListEvaluationRunsEndpointBase.cs",
        "observability/quality/Fdw.Services.Quality.Endpoints/Endpoints/Evaluations/ListLatestSubjectEvaluationRunsEndpointBase.cs",
        "observability/quality/Fdw.Services.Quality.Endpoints/Endpoints/Evaluations/RunEvaluationEndpointBase.cs",
        "observability/quality/Fdw.Services.Quality.Endpoints/Endpoints/Evaluations/RunSubjectEvaluationsEndpointBase.cs",
        "pipelines/Fdw.Operations/Audit/AdministrativeAuditService.cs",
        "pipelines/Fdw.Operations/Escalation/EscalationAlertStore.cs",
        "pipelines/Fdw.Operations/Evaluations/EvaluationEntryStore.cs",
        "pipelines/Fdw.Operations/Evaluations/EvaluationJudgmentStore.cs",
        "pipelines/Fdw.Operations/Evaluations/HclLcl/EvaluationSampleStore.cs",
        "pipelines/Fdw.Operations/Execution/ExecutionTrackingService.cs",
        "pipelines/Fdw.Operations/Policies/PolicyHoldStore.cs",
        "pipelines/Fdw.Services.Etl/Execution/Answering/AnswerRequests.cs",
        "pipelines/Fdw.Services.Etl/Execution/AtOnceRecovery/PipelineHalfDoneRunRecords.cs",
        "pipelines/Fdw.Services.Etl/Execution/PipelineRequestProcessor.cs",
        "pipelines/Fdw.Services.Etl/Execution/PipelineRunAcceptance.cs",
        "pipelines/Fdw.Services.Etl/Execution/PipelineRunHistory.cs",
        "pipelines/Fdw.Services.Etl/Execution/PipelineRunOpening.cs",
        "pipelines/Fdw.Services.Etl/Execution/PipelineRunOutputs.cs",
        "pipelines/Fdw.Services.Etl/Execution/PipelineRunRecords.cs",
        "pipelines/Fdw.Services.Etl/Execution/PipelineRunRequestStore.cs",
        "pipelines/Fdw.Services.Etl/Execution/PipelineStepClaims.cs",
        "pipelines/Fdw.Services.Etl/Execution/PipelineStoredRunStarter.cs",
        "pipelines/Fdw.Services.Etl/Execution/PipelineTriggerKeys.cs",
        "pipelines/Fdw.Services.Etl/Execution/RunStream.cs",
        "pipelines/Fdw.Services.Etl/PipelineExecutionRegistration.cs",
        "pipelines/Fdw.Services.Pipelines.Endpoints/Endpoints/Pipelines/BulkPipelineStatusEndpointBase.cs",
        "pipelines/Fdw.Services.Pipelines.Endpoints/Endpoints/Pipelines/GetPipelineExecutionEndpointBase.cs",
        "pipelines/Fdw.Services.Pipelines.Endpoints/Endpoints/Pipelines/GetPipelineHistoryEndpointBase.cs",
        "pipelines/Fdw.Services.Pipelines.Endpoints/Endpoints/Pipelines/ListPipelineHistoryEndpointBase.cs",

        // The scheduler alone calls it, for a fire of its own.
        "scheduling/Fdw.Services.Scheduling/Execution/ScheduleFireRecorder.cs",
    ];

    // Each reads or writes the data of the person or the run it acts for, and none the platform's operational store.
    private static readonly string[] MainUsers =
    [
        "calculations/Fdw.Calculations.Endpoints/ExecuteCalculationEndpointBase.cs",
        "calculations/Fdw.Calculations/CalculationContext.cs",
        "data/Fdw.Services.Data.Endpoints/Endpoints/Data/Graph/PreviewGraphDataSetEndpointBase.cs",
        "data/Fdw.Services.Data/ColumnValues/ContainerColumnValues.cs",
        "data/Fdw.Services.Data/DataOptionRows/DataOptionRowService.cs",
        "data/Fdw.Services.Data/DataQuery/DataSetQuery.cs",
        "data/Fdw.Services.Data/MainDataGatewayImplementation.cs",
        "data/Fdw.Services.Data/Visualization/StatSetService.cs",
        "endpoints/Fdw.Web.RestEndpoints/Caching/RowIdETagProvider.cs",
        "observability/quality/Fdw.Services.Quality.Endpoints/Endpoints/Evaluations/RunEvaluationEndpointBase.cs",
        "observability/quality/Fdw.Services.Quality.Endpoints/Endpoints/Evaluations/RunSubjectEvaluationsEndpointBase.cs",
        "observability/testing/Fdw.Services.DataTests/DefaultDataTestServiceType.cs",
        "pipelines/Fdw.Services.Etl/Graphs/GraphPipeline.cs",
        "schema/Fdw.Schema.Endpoints/Endpoints/Schema/Discovery/DataPreviewEndpointBase.cs",
    ];

    public static List<string> FilesThatAskForTheMainGateway() =>
        CodeLines()
            .Where(line => MainGateway().IsMatch(line.Text) && !MainUsers.Contains(line.File, System.StringComparer.Ordinal))
            .Select(line => $"{line.File}: {line.Text.Trim()}")
            .ToList();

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

    [GeneratedRegex(@"DataGatewayNames\.Main\b", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex MainGateway();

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
