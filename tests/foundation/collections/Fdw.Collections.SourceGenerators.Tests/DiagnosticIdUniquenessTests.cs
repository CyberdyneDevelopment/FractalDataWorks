using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Fdw.Collections.Analyzers;
using Microsoft.CodeAnalysis;
using Shouldly;
using Xunit;

namespace Fdw.Collections.SourceGenerators.Tests;

/// <summary>
/// One Collections rule states one diagnostic id, over the generators and the analyzers together (FDW-9860). A consumer suppresses a rule by its id,
/// so an id two rules state silences both.
/// </summary>
public class DiagnosticIdUniquenessTests
{
    // Each is stated by a generator rule and by an analyzer rule, and both shipped in 1.8.1: renumbering either changes what a consumer's
    // suppression silences. The test fails on any other id stated twice, and when one of these stops being stated twice.
    private static readonly string[] StatedTwiceSinceBeforeTheTest = ["TC001", "TC002", "TC003", "TC004"];

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "SourceGen")]
    public void NoTwoRulesStateOneDiagnosticId()
    {
        var rules = Rules(typeof(ServiceTypeCollectionGenerator).Assembly)
            .Concat(Rules(typeof(RestrictedOptionCompilationAnalyzer).Assembly))
            .ToList();

        // Both assemblies answered, so the comparison below is not over an empty list.
        rules.ShouldContain(rule => string.Equals(rule.Id, "TC016", StringComparison.Ordinal));
        rules.ShouldContain(rule => string.Equals(rule.Id, "TC014", StringComparison.Ordinal));

        rules.GroupBy(rule => rule.Id, StringComparer.Ordinal)
            .Where(stated => stated.Select(rule => rule.MessageFormat.ToString()).Distinct(StringComparer.Ordinal).Count() > 1)
            .Select(stated => stated.Key)
            .Order(StringComparer.Ordinal)
            .ShouldBe(StatedTwiceSinceBeforeTheTest);
    }

    private static IEnumerable<DiagnosticDescriptor> Rules(Assembly assembly)
    {
        const BindingFlags Statics = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly;

        return assembly.GetTypes().SelectMany(type => type.GetFields(Statics)
            .Where(field => field.FieldType == typeof(DiagnosticDescriptor))
            .Select(field => (DiagnosticDescriptor)field.GetValue(null)!));
    }
}
