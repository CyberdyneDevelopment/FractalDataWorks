using System.Linq;
using System.Text.RegularExpressions;
using Fdw.Data.Abstractions.Results;
using Microsoft.CodeAnalysis;
using Shouldly;
using Xunit;

namespace Fdw.Data.SourceGenerators.Tests;

/// <summary>
/// FDW-5819: the generated MapFromReader and MapFromDictionary state the one failure they return, MappingFailed 90002, as
/// [ReturnsResultCodes(90002)]. The attribute on IPocoMapper is not inherited and the fix runner cannot write into generated code,
/// so the generator writes it. The class is sealed, so no package outside FDW can override either method: the list is exact.
/// </summary>
public class PocoMapperGeneratorResultCodeListTests
{
    private const string Attribute = @"\[global::Fdw\.Results\.ReturnsResultCodes\(90002\)\]";

    private static string Generate(string typeName, string direction)
    {
        var source = $@"
using Fdw.Data;

namespace Test;

[GenerateMapper{direction}]
public class {typeName}
{{
    public int Id {{ get; set; }}
    public string Name {{ get; set; }} = string.Empty;
}}
";
        var (compilation, diagnostics) = CompilationHelper.RunGenerator(source);

        diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
        var generated = CompilationHelper.GetGeneratedOutput(compilation, typeName + "PocoMapper.g.cs");
        generated.ShouldNotBeNull();
        return generated;
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "SourceGen")]
    public void MapFromReaderStatesMappingFailedAsItsOnlyCode()
    {
        var generated = Generate("ReaderListDto", string.Empty);

        Regex.IsMatch(generated, Attribute + @"\s+public override global::Fdw\.Results\.Result<object> MapFromReader\(").ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "SourceGen")]
    public void MapFromDictionaryStatesMappingFailedAsItsOnlyCode()
    {
        var generated = Generate("DictionaryListDto", string.Empty);

        Regex.IsMatch(generated, Attribute + @"\s+public override global::Fdw\.Results\.Result<object> MapFromDictionary\(").ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "SourceGen")]
    public void NoOtherGeneratedMemberCarriesTheList()
    {
        var generated = Generate("TwoListDto", string.Empty);

        Regex.Matches(generated, Attribute).Count.ShouldBe(2);
        generated.ShouldNotContain("ReturnsResultCodeRange");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "SourceGen")]
    public void BothDirectionStatesTheListOnBothReadMethods()
    {
        var generated = Generate("BothListDto", "(Direction = typeof(BothMapperDirection))");

        Regex.Matches(generated, Attribute).Count.ShouldBe(2);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "SourceGen")]
    public void OutputDirectionHasNoReadMethodsAndNoList()
    {
        var generated = Generate("OutputListDto", "(Direction = typeof(OutputMapperDirection))");

        generated.ShouldNotContain("ReturnsResultCodes");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "SourceGen")]
    public void TheGeneratedClassIsSealedSoTheListIsExact()
    {
        var generated = Generate("SealedListDto", string.Empty);

        Regex.IsMatch(generated, @"public sealed class SealedListDtoPocoMapper : PocoMapperBase").ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "SourceGen")]
    public void TheNumberInTheListIsTheNumberOfMappingFailed()
    {
        new MappingFailedCode().EventId.ShouldBe(90002);
    }
}
