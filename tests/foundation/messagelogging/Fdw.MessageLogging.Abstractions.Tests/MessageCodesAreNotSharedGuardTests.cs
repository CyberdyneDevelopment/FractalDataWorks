using System.Text.RegularExpressions;
using Match = System.Text.RegularExpressions.Match;

namespace Fdw.MessageLogging.Abstractions.Tests;

/// <summary>Two different messages never have the same code (FDW-10126).</summary>
/// <remarks>
/// A message that several Log classes repeat under the same method, such as DocumentNotFound of the Roslyn translators, may have one code in all of them.
/// </remarks>
public sealed class MessageCodesAreNotSharedGuardTests
{
    // The source has 7,316 messages. A scan that finds far fewer no longer reads the declarations.
    private const int FewestMessages = 7000;

    private static readonly Regex Declaration = new(@"^[ \t]*\[MessageLogging\(", RegexOptions.Compiled | RegexOptions.Multiline);

    private static readonly Regex Message = new(
        @"\[MessageLogging\((?<stated>(?:""(?:[^""\\]|\\.)*""|[^""])*?)\)\]\s*(?:\[(?:""(?:[^""\\]|\\.)*""|[^""\]])*\]\s*|//[^\n]*\n\s*)*(?:(?:public|internal|private|protected)\s+)?static\s+partial\s+[\w<>?.,\s]+?\s(?<method>\w+)\s*(?:<[^>]*>)?\(",
        RegexOptions.Compiled);

    private static readonly Regex ClassTypeCode = new(@"MessageLoggingTypeCode\(\s*""(?<code>[A-Z0-9]+)""", RegexOptions.Compiled);

    private static readonly Regex OwnTypeCode = new(@"\bTypeCode\s*=\s*(?:new\s*(?:char)?\s*\[\s*\]\s*\{|\[)(?<letters>[^}\]]*)[}\]]", RegexOptions.Compiled);

    private static readonly Regex Letter = new(@"'(?<letter>[A-Z0-9])'", RegexOptions.Compiled);

    private static readonly Regex EventId = new(@"\bEventId\s*=\s*(?<id>\w+)", RegexOptions.Compiled);

    private static readonly Regex Constant = new(@"\bconst\s+int\s+(?<name>\w+)\s*=\s*(?<id>\d+)", RegexOptions.Compiled);

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public void TwoDifferentMessagesNeverHaveTheSameCode()
    {
        var sources = Sources();

        sources.Sum(source => Message.Count(source)).ShouldBe(sources.Sum(source => Declaration.Count(source)), "a message was not read; the pattern of this guard must be updated");
        sources.Sum(source => Message.Count(source)).ShouldBeGreaterThanOrEqualTo(FewestMessages, "the messages were not found; the pattern of this guard must be updated");

        SharedCodes(sources).ShouldBeEmpty("each of these codes has two different messages: give the more specialized one a type code of its own (TypeCode on the method) and keep its number");
    }

    [Theory]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    [InlineData("EventId = 20001", "EventId = 20002", "")]
    [InlineData("EventId = 20001", "EventId = 20001", "ONE-20001")]
    [InlineData("EventId = 20001", "EventId = 20001, TypeCode = new[] { 'T', 'W', 'O' }", "")]
    [InlineData("EventId = 20001, TypeCode = ['T', 'W', 'O']", "EventId = 20001, TypeCode = new[] { 'T', 'W', 'O' }", "TWO-20001")]
    [InlineData("EventId = 20001", "EventId = RefusedId", "ONE-20001")]
    public void TheGuardReadsTheCodeOfAMessage(string first, string second, string shared)
        => string.Join(',', SharedCodes([Source(first, "Missing", second, "Refused")])).ShouldBe(shared);

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public void AMessageRepeatedUnderTheSameMethodMayKeepItsCode()
        => SharedCodes([Source("EventId = 20001", "Missing", "EventId = 20001", "Missing")]).ShouldBeEmpty();

    private static string Source(string first, string firstMethod, string second, string secondMethod)
        => $$"""
            [MessageLoggingTypeCode("ONE")]
            public static partial class OneLog<T>
            {
                private const int RefusedId = 20001;

                [MessageLogging({{first}}, Level = LogLevel.Error, Message = "The '{name}' (first) is [missing]")]
                public static partial IGenericMessage {{firstMethod}}(ILogger<T> logger, string name);

                [MessageLogging({{second}}, Level = LogLevel.Error, Message = "The '{name}' is refused")]
                public static partial IGenericMessage {{secondMethod}}(ILogger<T> logger, string name);
            }
            """;

    private static List<string> SharedCodes(IReadOnlyList<string> sources)
        =>
        [
            .. sources
                .SelectMany(source => Message.Matches(source).Select(message => (Code: CodeOf(source, message), Method: message.Groups["method"].Value)))
                .GroupBy(message => message.Code, message => message.Method, StringComparer.Ordinal)
                .Where(methods => methods.Distinct(StringComparer.Ordinal).Count() > 1)
                .Select(methods => methods.Key),
        ];

    private static string CodeOf(string source, Match message)
        => $"{TypeCodeOf(source, message.Groups["stated"].Value)}-{EventIdOf(source, message.Groups["stated"].Value)}";

    // A message's own type code comes before the one of its class.
    private static string TypeCodeOf(string source, string stated)
        => OwnTypeCode.Match(stated) is { Success: true } own
            ? string.Concat(Letter.Matches(own.Groups["letters"].Value).Select(letter => letter.Groups["letter"].Value))
            : ClassTypeCode.Match(source).Groups["code"].Value;

    // An event number is a literal or a constant of the same file.
    private static string EventIdOf(string source, string stated)
    {
        var id = EventId.Match(stated).Groups["id"].Value;
        return char.IsAsciiDigit(id[0])
            ? id
            : Constant.Matches(source).Single(constant => string.Equals(constant.Groups["name"].Value, id, StringComparison.Ordinal)).Groups["id"].Value;
    }

    private static List<string> Sources()
    {
        var root = SourceRoot();
        return
        [
            .. Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
                .Where(file => !IsBuildOutput(Path.GetRelativePath(root, file)))
                .Select(file => File.ReadAllText(file).ReplaceLineEndings("\n"))
                .Where(source => Declaration.IsMatch(source)),
        ];
    }

    private static bool IsBuildOutput(string file)
        => file.Split(Path.DirectorySeparatorChar).Any(folder => folder is "obj" or "bin");

    // The first folder above the test assembly that holds Directory.Build.props and src: public/ here, the repository's root on the GitHub mirror.
    private static string SourceRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Directory.Build.props")) && Directory.Exists(Path.Combine(directory.FullName, "src")))
                return Path.Combine(directory.FullName, "src");

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate the src folder (beside Directory.Build.props) above the test output directory.");
    }
}
