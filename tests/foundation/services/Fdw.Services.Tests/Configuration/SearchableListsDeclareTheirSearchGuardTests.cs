using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Tests.Configuration;

/// <summary>FDW-11164: every list that offers a search has something that answers it.</summary>
[Collection(nameof(ServicesTestCollection))]
public sealed class SearchableListsDeclareTheirSearchGuardTests
{
    private const string Declares = "IReadOnlyList<string> SearchedFields";

    // Each route with Searchable => true, the file that answers its search, and the text that shows it does.
    private static readonly Dictionary<string, (string File, string Shows)> Answered = new(StringComparer.Ordinal)
    {
        ["ListAppsEndpointBase"] = ("AppConfigurationProvider", Declares),
        ["ListCalculationEntitiesEndpointBase"] = ("CalculationConfigurationProvider", Declares),
        ["ListConnectionsEndpointBase"] = ("ConnectionConfigurationProvider", Declares),
        ["ListDataSetsEndpointBase"] = ("DataSetConfigurationProvider", Declares),
        ["ListDataStoreContainersEndpointBase"] = ("DataStoreContainerPages", "SearchedColumns"),
        ["ListDataStoresEndpointBase"] = ("DataStoreConfigurationProvider", Declares),
        ["ListDataViewsEndpointBase"] = ("DataSetVariationListProvider", Declares),
        ["ListEvaluationsEndpointBase"] = ("EvaluationConfigurationProvider", Declares),
        ["ListGlossaryTermsEndpointBase"] = ("GlossaryTermFilter", "search.Filter(TextProperties"),
        ["ListIdentitiesEndpointBase"] = ("IdentityServiceConfigurationProvider", Declares),
        ["ListNotificationListsEndpointBase"] = ("NotificationLists", "search.Match"),
        ["ListNotificationRulesEndpointBase"] = ("NotificationRuleConfigurationProvider", Declares),
        ["ListNotificationsEndpointBase"] = ("NotificationConfigurationProvider", Declares),
        ["ListPermissionsEndpointBase"] = ("PermissionConfigurationProvider", Declares),
        ["ListPipelinesEndpointBase"] = ("PipelineServiceConfigurationProvider", Declares),
        ["ListPoliciesEndpointBase"] = ("PolicyConfigurationProvider", Declares),
        ["ListRolesEndpointBase"] = ("RoleConfigurationProvider", Declares),
        ["ListSchedulesEndpointBase"] = ("ScheduleConfigurationProvider", Declares),
        ["ListScriptsEndpointBase"] = ("ScriptConfigurationProvider", Declares),
        ["ListServerSettingsEndpointBase"] = ("ServerSettingConfigurationProvider", Declares),
        ["ListTagsEndpointBase"] = ("TagConfigurationProvider", Declares),
        ["ListTransformationsEndpointBase"] = ("TransformationConfigurationProvider", Declares),
        ["ListUsersEndpointBase"] = ("UserConfigurationProvider", Declares),
        ["ListWebhooksEndpointBase"] = ("WebhookTriggerConfigurationProvider", Declares),
        ["ListWorkspaceItemsEndpointBase"] = ("WorkspaceItems", "query.Search"),
        ["ListWorkspacesEndpointBase"] = ("WorkspaceConfigurationProvider", Declares),
        // A lookup turns its search into a filter of its own.
        ["LookupEndpointBase"] = ("LookupEndpointBase", "Search.Filter"),
        ["SearchDataStoreContainersEndpointBase"] = ("DataStoreContainerPages", "SearchedColumns"),
    };

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void EveryListThatOffersASearchAnswersIt()
    {
        var sources = Sources();
        var searchable = sources
            .Where(source => source.Value.Contains("Searchable => true", StringComparison.Ordinal))
            .Select(source => source.Key)
            .ToList();

        searchable.Except(Answered.Keys, StringComparer.Ordinal).ShouldBeEmpty(
            "add each of these routes to this guard, with the file that answers its search");
        Answered.Keys.Except(searchable, StringComparer.Ordinal).ShouldBeEmpty("these routes no longer offer a search");
        Answered.Where(route => !sources.TryGetValue(route.Value.File, out var source) || !source.Contains(route.Value.Shows, StringComparison.Ordinal))
            .Select(route => route.Key)
            .ShouldBeEmpty("a search on each of these routes would be refused as not declared");
    }

    private static Dictionary<string, string> Sources()
    {
        var root = SourceRoot();
        return Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
            .Where(file => !Path.GetRelativePath(root, file).Split(Path.DirectorySeparatorChar).Any(folder => folder is "obj" or "bin"))
            .GroupBy(file => Path.GetFileNameWithoutExtension(file), StringComparer.Ordinal)
            .ToDictionary(files => files.Key, files => string.Join('\n', files.Select(File.ReadAllText)), StringComparer.Ordinal);
    }

    private static string SourceRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Directory.Build.props")) && Directory.Exists(Path.Combine(directory.FullName, "src")))
                return Path.Combine(directory.FullName, "src");

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("No folder above the test assembly holds Directory.Build.props and src.");
    }
}
