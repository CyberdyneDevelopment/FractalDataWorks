using System.Text.RegularExpressions;

namespace Fdw.Services.Data.Abstractions.Tests.Steps;

/// <summary>
/// The scan of the public source folder that PlatformConnectionLiteralTests made, moved here with its folders, patterns and exclusions unchanged.
/// The names of the connections a host declares (platform, server, auth) are declared by the host, in its <c>configurationSchema.json</c>, and nowhere in code.
/// There is no declaration site in source and no default: every reader takes the name from <c>PlatformConnection</c>, <c>ServerConnection</c> or
/// <c>AuthConnection</c> (or from the request's configuration gateway), and those hold only what the host declared.
/// </summary>
internal static partial class ConnectionNameScan
{
    public const string LiteralReason = "read PlatformConnection/ServerConnection/AuthConnection .Name (or the request's configuration gateway ConnectionName) instead of a literal; the host declares the names in configurationSchema.json";

    public const string DefaultDataStoreNameReason = "a type option is built before the host reads its schema, so defaultDataStoreName must be () => <holder>.Name, read when asked, never a string captured at construction";

    public const string WritableNameReason = "a connection name is declared by the host's schema; no code sets it";

    private static readonly string[] Literals = ["\"PlatformConfiguration\"", "\"ServerConfiguration\"", "\"AuthDb\"", "\"AegisConfiguration\""];

    public static IEnumerable<string> FilesWithCodeLiteral()
    {
        var src = SourceRoot();
        return SourceFiles()
            .Where(file => File.ReadLines(file).Any(line => IsCode(line) && Literals.Any(literal => line.Contains(literal, System.StringComparison.Ordinal))))
            .Select(file => Path.GetRelativePath(src, file).Replace('\\', '/'));
    }

    public static List<string> DefaultDataStoreNamesNotReadFromAHolder() =>
        SourceFiles()
            .Where(file => !file.EndsWith("ServiceTypeBase.cs", System.StringComparison.Ordinal))
            .SelectMany(file => File.ReadLines(file).Where(line => IsCode(line) && line.Contains("defaultDataStoreName:", System.StringComparison.Ordinal) && !LazyHolderRead().IsMatch(line)).Select(line => $"{Path.GetFileName(file)}: {line.Trim()}"))
            .ToList();

    public static List<string> FilesWithAWritableName() =>
        SourceFiles()
            .Where(file => File.ReadLines(file).Any(line => IsCode(line) && WritableHolder().IsMatch(line)))
            .Select(file => Path.GetFileName(file))
            .ToList();

    [GeneratedRegex(@"defaultDataStoreName:\s*\(\)\s*=>\s*(Platform|Server|Auth)Connection\.Name\b", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex LazyHolderRead();

    [GeneratedRegex(@"\b(Platform|Server|Auth)Connection\.Name\s*=(?![=>])|set\s*=>\s*\w+\.ConfigurationConnection\s*=", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex WritableHolder();

    private static IEnumerable<string> SourceFiles() =>
        Directory.EnumerateFiles(SourceRoot(), "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", System.StringComparison.Ordinal) && !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", System.StringComparison.Ordinal));

    private static bool IsCode(string line) => !Regex.IsMatch(line, @"^\s*//");

    private static string SourceRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            // public/ is the folder holding both Directory.Build.props and src/; projects sit in domain folders below src/,
            // so the root is found by the repo's own marker, never by one project's path.
            if (File.Exists(Path.Combine(directory.FullName, "Directory.Build.props")) && Directory.Exists(Path.Combine(directory.FullName, "src")))
            {
                return Path.Combine(directory.FullName, "src");
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate the public/src folder (beside Directory.Build.props) above the test output directory.");
    }
}
