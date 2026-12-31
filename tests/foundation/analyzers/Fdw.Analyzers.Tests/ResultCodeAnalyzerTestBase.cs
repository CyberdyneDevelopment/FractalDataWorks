using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Testing;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// Base for the tests of the result-code rules (FDW064 to FDW067, and the guards of FDW013 and FDW057), which compile
/// their source against the real Fdw assemblies: the rules resolve the real symbols, and a test against types declared in the source
/// would pass while the rule matched nothing in the framework (FDW-5476).
/// </summary>
/// <typeparam name="TAnalyzer">The analyzer under test.</typeparam>
public abstract class ResultCodeAnalyzerTestBase<TAnalyzer>
    where TAnalyzer : DiagnosticAnalyzer, new()
{
    /// <summary>
    /// Verifies that <paramref name="source"/> reports exactly the diagnostics marked in it, with the given rules switched on in
    /// an <c>.editorconfig</c> as a domain switches them on. A rule that ships disabled reports nothing without it.
    /// </summary>
    /// <param name="source">The source, with <c>{|ID:text|}</c> around each expected diagnostic.</param>
    /// <param name="switchedOn">The ids of the rules to switch on, as errors.</param>
    /// <returns>The task that runs the verification.</returns>
    protected static Task Verify(string source, params string[] switchedOn) =>
        Run(source, null, EditorConfig(switchedOn));

    /// <summary>
    /// As <see cref="Verify(string, string[])"/>, with <paramref name="library"/> compiled as a separate assembly that
    /// <paramref name="source"/> references, so what a rule reads from a callee it reads from metadata.
    /// </summary>
    /// <param name="source">The source, with <c>{|ID:text|}</c> around each expected diagnostic.</param>
    /// <param name="library">The source of the assembly the first references.</param>
    /// <param name="switchedOn">The ids of the rules to switch on, as errors.</param>
    /// <returns>The task that runs the verification.</returns>
    protected static Task VerifyWithLibrary(string source, string library, params string[] switchedOn) =>
        Run(source, library, EditorConfig(switchedOn));

    /// <summary>
    /// Verifies the diagnostics of <paramref name="source"/> by their text as well as their place, with the given rules switched on:
    /// the source marks each place <c>{|#0:text|}</c>, and <paramref name="expected"/> states the rule and the message at it.
    /// </summary>
    /// <param name="source">The source, with <c>{|#n:text|}</c> around each expected diagnostic.</param>
    /// <param name="library">The source of the assembly the first references; <see langword="null"/> for none.</param>
    /// <param name="switchedOn">The ids of the rules to switch on, as errors.</param>
    /// <param name="expected">What is expected at each marked place.</param>
    /// <returns>The task that runs the verification.</returns>
    protected static Task VerifyMessages(string source, string? library, string[] switchedOn, params DiagnosticResult[] expected) =>
        Run(source, library, EditorConfig(switchedOn), expected);

    /// <summary>
    /// Verifies that the rule <paramref name="id"/> stays silent where no domain has switched it on, and reports where one has.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Why the repository's own file and not an empty one: the verifier enables every diagnostic of the analyzer under test, those
    /// that ship disabled included, so a source with no switch at all reports. What keeps a rule silent in the build is the
    /// <c>none</c> that <c>public/.editorconfig</c> sets for it, so the first half runs under that file, as it stands: delete the
    /// line and this fails.
    /// </para>
    /// <para>
    /// The second half appends the section of a domain that has switched the rule on, after the repository's own, and expects the
    /// marked diagnostic. A later section of the same file wins over an earlier one, as a domain's folder section wins over
    /// the file-wide <c>none</c>.
    /// </para>
    /// </remarks>
    /// <param name="markedSource">The source, with <c>{|ID:text|}</c> around each diagnostic the rule reports once switched on.</param>
    /// <param name="library">The source of the assembly the first references; <see langword="null"/> for none.</param>
    /// <param name="id">The id of the rule.</param>
    /// <returns>The task that runs both verifications.</returns>
    protected static async Task VerifySwitch(string markedSource, string? library, string id)
    {
        var repository = RepositoryEditorConfig();
        await Run(Unmarked(markedSource), library, repository);
        await Run(markedSource, library, repository + "\n[*.cs]\ndotnet_diagnostic." + id + ".severity = error\n");
    }

    /// <summary>
    /// Verifies that the rule <paramref name="id"/> ships disabled, stays silent where it is off, and reports under the repository's own
    /// <c>public/.editorconfig</c>, which turns it on for every domain.
    /// </summary>
    /// <remarks>The verifier enables every diagnostic of the analyzer under test, so the silent half sets the rule to <c>none</c>.</remarks>
    /// <param name="markedSource">The source, with <c>{|ID:text|}</c> around each diagnostic the rule reports once switched on.</param>
    /// <param name="library">The source of the assembly the first references; <see langword="null"/> for none.</param>
    /// <param name="id">The id of the rule.</param>
    /// <returns>The task that runs both verifications.</returns>
    protected static async Task VerifyOnInTheRepository(string markedSource, string? library, string id)
    {
        Assert.False(new TAnalyzer().SupportedDiagnostics.Single(rule => string.Equals(rule.Id, id, StringComparison.Ordinal)).IsEnabledByDefault);
        await Run(Unmarked(markedSource), library, "root = true\n\n[*.cs]\ndotnet_diagnostic." + id + ".severity = none\n");
        await Run(markedSource, library, RepositoryEditorConfig());
    }

    private static Task Run(string source, string? library, string editorConfig, params DiagnosticResult[] expected)
    {
        var test = new CSharpAnalyzerTest<TAnalyzer, DefaultVerifier>
        {
            TestCode = source,
            ReferenceAssemblies = FdwTestReferences.Framework,
        };

        test.TestState.AdditionalReferences.AddRange(FdwTestReferences.All);
        test.TestState.AnalyzerConfigFiles.Add(("/.editorconfig", editorConfig));
        test.ExpectedDiagnostics.AddRange(expected);

        if (library is not null)
        {
            var project = test.TestState.AdditionalProjects["Library"];
            project.Sources.Add(("/Library/Library.cs", library));
            project.ReferenceAssemblies = FdwTestReferences.Framework;
            project.AdditionalReferences.AddRange(FdwTestReferences.All);
            test.TestState.AdditionalProjectReferences.Add("Library");
        }

        return test.RunAsync(TestContext.Current.CancellationToken);
    }

    // The repository's root holds Directory.Build.props and src/, here and in the GitHub mirror, so no folder's name is used.
    private static string RepositoryEditorConfig()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var path = Path.Combine(directory.FullName, ".editorconfig");
            if (File.Exists(Path.Combine(directory.FullName, "Directory.Build.props")) && Directory.Exists(Path.Combine(directory.FullName, "src")) && File.Exists(path))
            {
                return File.ReadAllText(path);
            }
        }

        throw new InvalidOperationException("No .editorconfig was found beside Directory.Build.props and src/ above '" + AppContext.BaseDirectory + "'.");
    }

    // Why a scan and not a pattern: the markup is {|ID:text|} and nothing else in these sources contains '{|' or '|}'.
    private static string Unmarked(string source)
    {
        var text = new StringBuilder();
        for (var index = 0; index < source.Length; index++)
        {
            if (source[index] == '{' && index + 1 < source.Length && source[index + 1] == '|')
            {
                index = source.AsSpan(index).IndexOf(':') is var found and >= 0 ? index + found : -1;
            }
            else if (source[index] == '|' && index + 1 < source.Length && source[index + 1] == '}')
            {
                index++;
            }
            else
            {
                text.Append(source[index]);
            }
        }

        return text.ToString();
    }

    private static string EditorConfig(string[] switchedOn) =>
        "root = true\n\n[*.cs]\n" + string.Concat(switchedOn.Select(id => "dotnet_diagnostic." + id + ".severity = error\n"));
}
