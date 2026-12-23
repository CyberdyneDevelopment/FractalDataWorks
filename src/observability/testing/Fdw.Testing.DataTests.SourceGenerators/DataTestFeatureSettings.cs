using System;
using System.IO;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Fdw.Testing.DataTests.SourceGenerators;

/// <summary>The MSBuild properties the generator reads. The test package declares each one's default; a project states another.</summary>
internal sealed class DataTestFeatureSettings
{
    public const string ProjectDirectoryProperty = "ProjectDir";
    public const string NamespaceProperty = "RootNamespace";
    public const string LanguageProperty = "FdwDataTestLanguage";
    public const string MessagesProperty = "FdwDataTestMessagesFolder";

    private DataTestFeatureSettings(string projectDirectory, string rootNamespace, string language, string messagesFolder, string notStated)
    {
        ProjectDirectory = projectDirectory;
        RootNamespace = rootNamespace;
        Language = language;
        MessagesFolder = messagesFolder;
        NotStated = notStated;
    }

    public string ProjectDirectory { get; }

    public string RootNamespace { get; }

    public string Language { get; }

    public string MessagesFolder { get; }

    /// <summary>The first property that is not stated; empty when all are.</summary>
    public string NotStated { get; }

    /// <summary>The path of a listed file from the project, with forward slashes; a file outside the project keeps its file name.</summary>
    public string UriOf(string path)
    {
        var root = ProjectDirectory.Replace('\\', '/').TrimEnd('/') + "/";
        var full = path.Replace('\\', '/');
        return full.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? full.Substring(root.Length) : Path.GetFileName(path);
    }

    public static DataTestFeatureSettings From(AnalyzerConfigOptions options)
    {
        var missing = string.Empty;
        string Stated(string property)
        {
            if (options.TryGetValue("build_property." + property, out var value) && !string.IsNullOrWhiteSpace(value)) return value;
            if (missing.Length == 0) missing = property;
            return string.Empty;
        }

        var directory = Stated(ProjectDirectoryProperty);
        var rootNamespace = Stated(NamespaceProperty);
        var language = Stated(LanguageProperty);
        var messages = Stated(MessagesProperty);
        return new DataTestFeatureSettings(directory, rootNamespace, language, messages, missing);
    }
}
