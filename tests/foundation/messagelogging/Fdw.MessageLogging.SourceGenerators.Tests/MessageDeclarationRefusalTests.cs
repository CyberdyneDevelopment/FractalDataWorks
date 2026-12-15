using Microsoft.CodeAnalysis;

namespace Fdw.MessageLogging.Generators.Tests;

/// <summary>
/// A message method states every part of its Code, text and level, or the generator refuses it with FDW081 (FDW-3475, FDW-3474).
/// Nothing is derived, hashed or assumed in the place of a part that is missing.
/// </summary>
public sealed class MessageDeclarationRefusalTests
{
    private const string Refusal = "FDW081";

    private static string Declaration(string classAttribute, string attribute, string parameters = "ILogger logger") => $$"""
        using Fdw.MessageLogging;
        using Fdw.Messages;
        using Microsoft.Extensions.Logging;

        namespace Sample;

        {{classAttribute}}
        public static partial class SampleLog
        {
            {{attribute}}
            public static partial IGenericMessage Refused({{parameters}});
        }
        """;

    private const string Complete = "[MessageLogging(EventId = 4001, Level = LogLevel.Error, Message = \"Refused\")]";

    private static void ShouldBeRefusedFor(GeneratorRun run, string part)
    {
        IReadOnlyList<Diagnostic> refusals = run.WithId(Refusal);
        refusals.Count.ShouldBe(1, string.Join(Environment.NewLine, run.Diagnostics));
        refusals[0].GetMessage().ShouldContain("'Refused'");
        refusals[0].GetMessage().ShouldContain(part);
        refusals[0].Severity.ShouldBe(DiagnosticSeverity.Error);
        run.EmittedText.ShouldNotContain("Refused(");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "SourceGen")]
    public void ADeclarationThatStatesEveryPartIsEmittedWithItsOwnCode()
    {
        GeneratorRun run = GeneratorHarness.Run(Declaration("[MessageLoggingTypeCode(\"SAMPLE\")]", Complete));

        run.WithId(Refusal).ShouldBeEmpty();
        run.EmittedText.ShouldContain("\"SAMPLE-4001\"");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "SourceGen")]
    public void AMethodMayStateItsOwnTypeCode()
    {
        GeneratorRun onMethod = GeneratorHarness.Run(Declaration(
            string.Empty,
            "[MessageLogging(EventId = 4001, Level = LogLevel.Error, Message = \"Refused\", TypeCode = new[] { 'M', 'E', 'T' })]"));

        onMethod.WithId(Refusal).ShouldBeEmpty();
        onMethod.EmittedText.ShouldContain("\"MET-4001\"");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "SourceGen")]
    public void AMethodWithNoTypeCodeFromItselfOrItsClassIsRefusedAndNotAssignedFdw()
    {
        GeneratorRun run = GeneratorHarness.Run(Declaration(string.Empty, Complete));

        ShouldBeRefusedFor(run, "TypeCode");
        run.EmittedText.ShouldNotContain("FDW-4001");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "SourceGen")]
    public void AMethodWithNoEventIdIsRefusedAndNoNumberIsMadeFromItsName()
    {
        GeneratorRun run = GeneratorHarness.Run(Declaration(
            "[MessageLoggingTypeCode(\"SAMPLE\")]",
            "[MessageLogging(Level = LogLevel.Error, Message = \"Refused\")]"));

        ShouldBeRefusedFor(run, "EventId");
        run.EmittedText.ShouldNotContain("SAMPLE-");
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-5")]
    [Trait("Priority", "P1")]
    [Trait("Category", "SourceGen")]
    public void AnEventIdThatIsNotAboveZeroIsRefused(string eventId)
    {
        GeneratorRun run = GeneratorHarness.Run(Declaration(
            "[MessageLoggingTypeCode(\"SAMPLE\")]",
            $"[MessageLogging(EventId = {eventId}, Level = LogLevel.Error, Message = \"Refused\")]"));

        ShouldBeRefusedFor(run, "EventId");
    }

    [Theory]
    [InlineData("")]
    [InlineData(", Message = \"\"")]
    [InlineData(", Message = \"   \"")]
    [Trait("Priority", "P1")]
    [Trait("Category", "SourceGen")]
    public void AMethodWithNoTextIsRefusedAndNoEmptyTextIsLogged(string message)
    {
        GeneratorRun run = GeneratorHarness.Run(Declaration(
            "[MessageLoggingTypeCode(\"SAMPLE\")]",
            $"[MessageLogging(EventId = 4001, Level = LogLevel.Error{message})]"));

        ShouldBeRefusedFor(run, "Message");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "SourceGen")]
    public void ALevelOfNoneIsRefusedAndIsNotLoggedAsInformation()
    {
        GeneratorRun run = GeneratorHarness.Run(Declaration(
            "[MessageLoggingTypeCode(\"SAMPLE\")]",
            "[MessageLogging(EventId = 4001, Level = LogLevel.None, Message = \"Refused\")]"));

        ShouldBeRefusedFor(run, "Level");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "SourceGen")]
    public void AMethodWithNoLevelAndNoLevelParameterIsRefused()
    {
        GeneratorRun run = GeneratorHarness.Run(Declaration(
            "[MessageLoggingTypeCode(\"SAMPLE\")]",
            "[MessageLogging(EventId = 4001, Message = \"Refused\")]"));

        run.WithId("SYSLIB1017").Count.ShouldBe(1, string.Join(Environment.NewLine, run.Diagnostics));
        run.EmittedText.ShouldNotContain("Refused(");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "SourceGen")]
    public void AMethodWhoseLevelIsAParameterStatesItsSeverityOrIsRefused()
    {
        GeneratorRun unstated = GeneratorHarness.Run(Declaration(
            "[MessageLoggingTypeCode(\"SAMPLE\")]",
            "[MessageLogging(EventId = 4001, Message = \"Refused\")]",
            "ILogger logger, LogLevel level"));

        ShouldBeRefusedFor(unstated, "Severity");

        GeneratorRun stated = GeneratorHarness.Run(Declaration(
            "[MessageLoggingTypeCode(\"SAMPLE\")]",
            "[MessageLogging(EventId = 4001, Message = \"Refused\", Severity = MessageSeverity.Warning, AutoMapSeverity = false)]",
            "ILogger logger, LogLevel level"));

        stated.WithId(Refusal).ShouldBeEmpty(string.Join(Environment.NewLine, stated.Diagnostics));
        stated.EmittedText.ShouldContain("\"SAMPLE-4001\"");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "SourceGen")]
    public void ASeverityThatIsNotAutomaticAndIsNotStatedIsRefusedAndIsNotTakenFromTheLevel()
    {
        GeneratorRun run = GeneratorHarness.Run(Declaration(
            "[MessageLoggingTypeCode(\"SAMPLE\")]",
            "[MessageLogging(EventId = 4001, Level = LogLevel.Error, Message = \"Refused\", AutoMapSeverity = false)]"));

        ShouldBeRefusedFor(run, "Severity");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "SourceGen")]
    public void RenamingAMethodOrItsClassLeavesItsCodeAsItWas()
    {
        GeneratorHarness.Run(Declaration("[MessageLoggingTypeCode(\"SAMPLE\")]", Complete)).EmittedText.ShouldContain("\"SAMPLE-4001\"");
        GeneratorHarness.Run(Declaration("[MessageLoggingTypeCode(\"SAMPLE\")]", Complete)
            .Replace("Refused", "Declined", StringComparison.Ordinal)
            .Replace("SampleLog", "OtherLog", StringComparison.Ordinal)).EmittedText.ShouldContain("\"SAMPLE-4001\"");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "SourceGen")]
    public void EveryPartThatIsMissingIsNamedAndTheMethodIsNamedInEachRefusal()
    {
        GeneratorRun run = GeneratorHarness.Run(Declaration(string.Empty, "[MessageLogging(Level = LogLevel.Error)]"));

        IReadOnlyList<Diagnostic> refusals = run.WithId(Refusal);
        refusals.Count.ShouldBe(3);
        refusals.Select(r => r.GetMessage()).ShouldAllBe(m => m.Contains("'Refused'", StringComparison.Ordinal));
        refusals.Any(r => r.GetMessage().Contains("TypeCode", StringComparison.Ordinal)).ShouldBeTrue();
        refusals.Any(r => r.GetMessage().Contains("EventId", StringComparison.Ordinal)).ShouldBeTrue();
        refusals.Any(r => r.GetMessage().Contains("Message", StringComparison.Ordinal)).ShouldBeTrue();
    }
}
