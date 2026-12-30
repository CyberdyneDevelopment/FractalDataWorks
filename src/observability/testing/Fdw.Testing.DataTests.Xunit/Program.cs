using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Fdw.Results;
using Fdw.Testing.DataTests.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Testing.DataTests.Xunit;

/// <summary>
/// The step check the package's build target runs after a test project compiles (FDW-9694):
/// <c>test-assembly language feature-files…</c>. Each unread step, and each file that cannot be read, is written as a build error.
/// </summary>
public static class Program
{
    private const string Code = "FDWDT003";

    /// <summary>Reads every listed feature with the keyword collection of the built test assembly.</summary>
    /// <param name="args">The test assembly, the default language and the feature files.</param>
    /// <returns>0 when every step is read; 1 when one is not; 2 when the arguments are not these.</returns>
    public static int Main(string[] args)
    {
        if (args is not { Length: >= 3 })
        {
            Console.Error.WriteLine("usage: <test assembly> <language> <feature file>...");
            return 2;
        }

        // A keyword the test project declares registers itself when its module loads.
        RuntimeHelpers.RunModuleConstructor(Assembly.LoadFrom(args[0]).ManifestModule.ModuleHandle);
        var errors = args.Skip(2).SelectMany(file => Errors(file, args[1])).ToList();
        foreach (var error in errors)
            Console.WriteLine(error);
        return errors.Count == 0 ? 0 : 1;
    }

    /// <summary>The build errors of one feature file.</summary>
    /// <param name="file">The file.</param>
    /// <param name="language">The language of a file with no language line.</param>
    /// <returns>One MSBuild error line for each step no keyword reads, or for the file that cannot be read.</returns>
    public static IReadOnlyList<string> Errors(string file, string language)
    {
        var vocabulary = DataTestVocabulary.FromKeywords(NullLogger<DataTestFeatureFile>.Instance);
        if (!vocabulary.HasSucceeded(out var vocabularyValue) || vocabularyValue is not { } keywords) return Unread(file, vocabulary);

        var read = DataTestFeatureReader.Read(
            keywords, new DataTestSource(file, File.ReadAllText(file), language), NullLogger<DataTestFeatureFile>.Instance);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } document) return Unread(file, read);

        // An outline's rows share their steps, so one line is reported once for each reason.
        return
        [
            .. document.Pickles.SelectMany(pickle => pickle.Steps)
                .Where(step => step.IsUndefined)
                .Select(step => Error(file, step.Line, step.Reason!.Message))
                .Distinct(StringComparer.Ordinal),
        ];
    }

    private static IReadOnlyList<string> Unread<T>(string file, Result<T> refusal) => [Error(file, 1, refusal.NoValueReason().Message)];

    private static string Error(string file, long line, string reason)
        => string.Create(
            CultureInfo.InvariantCulture, $"{file}({line}): error {Code}: {reason.ReplaceLineEndings(" ")}");
}
