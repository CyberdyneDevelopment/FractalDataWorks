using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Shouldly;
using Xunit;

namespace Fdw.Services.Tests.Configuration;

/// <summary>
/// FDW-10803: a runtime configuration read — one not made to show a person the record — reads
/// <c>ConfigurationReadOptions.WithoutFilledMembers</c>, so it does not resolve the description text and does not fail on a
/// server that states no DescriptionLanguage. This guard fails a filling-provider <c>Get</c> in the ETL run path, the pipeline
/// service or messaging dispatch that omits its read options, so a later edit does not reopen the no-language gap. The one
/// person-facing read in these folders (the data set schema, which serves field descriptions) keeps the whole read and is the
/// sole exception.
/// </summary>
[Collection(nameof(ServicesTestCollection))]
public sealed class ConfigurationRuntimeReadOptionsGuardTests
{
    // The configuration providers whose fill reads the description text: every IConfigurationOwnText provider, plus the two read
    // observers whose Fill composes the description (pipeline and messaging). A Get through one of these without stated options
    // resolves SettingDefinitions.DescriptionLanguage and fails on a no-language server.
    private static readonly string[] FillingProviders =
    [
        "ICalculationConfigurationProvider", "IConnectionConfigurationProvider",
        "IDataSetAnnotationConfigurationProvider", "IDataSetConfigurationProvider",
        "IDataStoreConfigurationProvider", "IEvaluationConfigurationProvider",
        "INotificationConfigurationProvider", "INotificationRuleConfigurationProvider",
        "IOrganizationRoleConfigurationProvider", "IPermissionConfigurationProvider",
        "IRoleConfigurationProvider", "IScheduleConfigurationProvider",
        "IScriptConfigurationProvider", "ITagConfigurationProvider",
        "ITransformationConfigurationProvider", "IWebhookTriggerConfigurationProvider",
        "IWorkspaceConfigurationProvider", "IPipelineConfigurationProvider",
        "IMessagingConfigurationProvider", "DataSetConfigurationProvider",
    ];

    // The run-path folders this guard covers, under public/src.
    private static readonly string[] ScopedFolders =
    [
        Path.Combine("pipelines", "Fdw.Services.Etl"),
        Path.Combine("pipelines", "Fdw.Services.Pipelines"),
        Path.Combine("notifications", "Fdw.Services.Messaging"),
        Path.Combine("notifications", "Fdw.Services.Notifications"),
    ];

    // The one kept filling read in these folders: the data set schema service composes field descriptions for the caller that
    // shows them, so it reads the whole record on purpose (FDW-10803). Keyed by file name.
    private static readonly HashSet<string> Exceptions = new(StringComparer.Ordinal)
    {
        "DataSetSchemaService.cs",
    };

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void EveryRuntimeConfigurationReadInTheRunPathStatesItsReadOptions()
    {
        var files = ScopedFiles().ToList();
        files.ShouldNotBeEmpty("the run-path source folders were not found to scan");

        var declaration = new Regex(
            @"\b(?:" + string.Join("|", FillingProviders) + @")\b\??\s+(_?[A-Za-z][A-Za-z0-9]*)",
            RegexOptions.Compiled);

        // A provider read through another object (resolution.Transformations, _services.Pipelines) is matched across files: a
        // PascalCase identifier declared as a filling provider is such a property. A file-local identifier is typed by its own
        // declaration only, so a same-named service field (IConnectionProvider _connections, IEtlPipelineProvider pipelines) is
        // not mistaken for a configuration provider.
        var crossFileNames = new HashSet<string>(StringComparer.Ordinal);
        var perFile = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var file in files)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (System.Text.RegularExpressions.Match declared in declaration.Matches(File.ReadAllText(file)))
            {
                names.Add(declared.Groups[1].Value);
                if (char.IsUpper(declared.Groups[1].Value[0]))
                    crossFileNames.Add(declared.Groups[1].Value);
            }

            perFile[file] = names;
        }

        var matched = 0;
        var unscoped = new List<string>();
        foreach (var file in files)
        {
            var receivers = new HashSet<string>(perFile[file], StringComparer.Ordinal);
            receivers.UnionWith(crossFileNames);
            if (receivers.Count == 0)
                continue;

            var read = new Regex(
                @"\b(?:" + string.Join("|", receivers.Select(Regex.Escape)) + @")\s*\??\s*\.\s*Get\s*\(",
                RegexOptions.Compiled);
            var text = File.ReadAllText(file);
            foreach (System.Text.RegularExpressions.Match call in read.Matches(text))
            {
                matched++;

                // The options, when stated, sit inside the call's own argument list a few tokens along.
                if (text.Substring(call.Index, Math.Min(300, text.Length - call.Index))
                        .Contains("ConfigurationReadOptions", StringComparison.Ordinal))
                    continue;
                if (Exceptions.Contains(Path.GetFileName(file)))
                    continue;

                var lineNo = text[..call.Index].Count(c => c == '\n') + 1;
                unscoped.Add($"{Path.GetFileName(file)}:{lineNo}: {text.Split('\n')[lineNo - 1].Trim()}");
            }
        }

        // A count below the reads known to exist means an identifier's type moved and the guard no longer sees it — stale, not safe.
        matched.ShouldBeGreaterThanOrEqualTo(12, "the filling-provider reads were not found; the guard's pattern is stale and must be updated");

        unscoped.ShouldBeEmpty(
            "a runtime configuration read in the ETL run path, the pipeline service or messaging dispatch must state its options "
            + "(ConfigurationReadOptions.WithoutFilledMembers) so it does not resolve the description text and fail on a server that "
            + "states no DescriptionLanguage (FDW-10803). A read that shows a person the record keeps the whole read and is listed in "
            + "Exceptions. Unscoped runtime reads:\n" + string.Join('\n', unscoped));
    }

    private static List<string> ScopedFiles()
    {
        if (SourceRoot() is not { } root)
            return [];

        return ScopedFolders
            .Select(folder => Path.Combine(root, folder))
            .Where(Directory.Exists)
            .SelectMany(dir => Directory.EnumerateFiles(dir, "*.cs", SearchOption.AllDirectories))
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                        && !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                        && !Path.GetFileName(file).Contains("Endpoint", StringComparison.Ordinal)
                        && !Path.GetFileName(file).Contains("Client", StringComparison.Ordinal))
            .ToList();
    }

    // The directory that holds public/src, walking up from the test assembly.
    private static string? SourceRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "public", "src")))
                return Path.Combine(directory.FullName, "public", "src");
        }

        return null;
    }
}
