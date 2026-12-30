using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Shouldly;
using Xunit;

namespace Fdw.Collections.SourceGenerators.Tests;

/// <summary>
/// Two messages of one collection with one Id or name fail the build (FDW-3478).
/// </summary>
public class MessageOptionDuplicateTests
{
    private const string Declarations = """
        using Fdw.Messages;
        using Fdw.Messages.Attributes;
        using Fdw.Collections.Attributes;

        namespace Test;

        public abstract class WidgetMessage : MessageTemplate<MessageSeverity>
        {
            protected WidgetMessage([TypeOptionId] int id, string name)
                : base(id, name, MessageSeverity.Error, "text", null, null)
            {
            }
        }

        public abstract class WidgetMessages { }

        """;

    [Theory]
    [InlineData(7, "Second", "Id")]
    [InlineData(8, "first", "Name")]
    [Trait("Priority", "P0")]
    [Trait("Category", "SourceGen")]
    public void ASecondMessageUnderOneIdOrNameReportsTc008(int id, string name, string property)
    {
        var diagnostics = Run(Option("FirstMessage", 7, "First") + Option("SecondMessage", id, name));

        var reported = diagnostics.Where(d => string.Equals(d.Id, "TC008", StringComparison.Ordinal)).ToList();
        reported.Count.ShouldBe(1);
        reported[0].Severity.ShouldBe(DiagnosticSeverity.Error);
        var message = reported[0].GetMessage(System.Globalization.CultureInfo.InvariantCulture);
        message.ShouldContain(property);
        message.ShouldContain("Test.FirstMessage");
        message.ShouldContain("Test.SecondMessage");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "SourceGen")]
    public void MessagesWithTheirOwnIdsAndNamesReportNothing()
    {
        Run(Option("FirstMessage", 7, "First") + Option("SecondMessage", 8, "Second")).ShouldBeEmpty();
    }

    private static string Option(string type, int id, string name) => $$"""

        [MessageOption(typeof(WidgetMessages))]
        public sealed class {{type}} : WidgetMessage
        {
            public {{type}}() : base({{id}}, "{{name}}") { }
        }

        """;

    private static System.Collections.Immutable.ImmutableArray<Diagnostic> Run(string options) =>
        RealGeneratorHelper.Run(new MessageOptionGenerator(), Declarations + options).GeneratorDiagnostics;
}
