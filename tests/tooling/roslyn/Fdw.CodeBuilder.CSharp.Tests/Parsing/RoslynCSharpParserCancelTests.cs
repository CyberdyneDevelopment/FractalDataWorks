using Fdw.CodeBuilder.CSharp.Parsing;
using Fdw.CodeBuilder.CSharp.Results;
using Fdw.Results;

namespace Fdw.CodeBuilder.CSharp.Tests.Parsing;

/// <summary>
/// FDW-6066: a parse its caller cancelled comes back as a cancelled result (ParseCancelled, 10010, Warning), not as a failure.
/// </summary>
public sealed class RoslynCSharpParserCancelTests
{
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public async Task AParseItsCallerCancelledComesBackCancelled()
    {
        using var caller = new CancellationTokenSource();
        await caller.CancelAsync();

        var result = await new RoslynCSharpParser().Parse("class Test { }", cancellationToken: caller.Token);

        result.IsCancelled.ShouldBeTrue();
        result.HasSucceeded(out _).ShouldBeFalse();
        result.IsFailure.ShouldBeFalse();
        result.ResultCode().ShouldBe(CancelledResult.ResultCode);
        // Why the message (FDW-8212): a 2.0 cancel keeps the cancelled code as its Code, and the domain's code gives its message.
        result.Messages.ShouldHaveSingleItem().Code.ShouldBe(CodeBuilderCSharpResultCodes.ByName("ParseCancelled").Code);
        CodeBuilderCSharpResultCodes.ByName("ParseCancelled").Severity.Name.ShouldBe("Warning");
    }
}
