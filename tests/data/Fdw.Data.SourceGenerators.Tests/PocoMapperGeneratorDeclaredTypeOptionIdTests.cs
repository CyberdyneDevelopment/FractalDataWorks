using System;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Shouldly;
using Xunit;

namespace Fdw.Data.SourceGenerators.Tests;

/// <summary>
/// FDW-5893: the generator that writes a mapper's [TypeOption] writes its publication too. Fdw.Collections.SourceGenerators cannot: a generator
/// sees the compilation it is given, never another generator's output, so every mapper option stayed unpublished (114 of them in the
/// whole-branch run).
/// </summary>
public class PocoMapperGeneratorDeclaredTypeOptionIdTests
{
    private const string Source = @"
using Fdw.Data;

namespace Test;

[GenerateMapper]
public class PublishedDto
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
}
";

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "SourceGen")]
    public void TheGeneratedFileStatesTheOptionItDeclaresBeforeItsNamespace()
    {
        var (compilation, _) = CompilationHelper.RunGenerator(Source);
        var generated = CompilationHelper.GetGeneratedOutput(compilation, "PublishedDtoPocoMapper.g.cs");

        generated.ShouldNotBeNull();
        var publication = Regex.Match(generated, @"\[assembly: DeclaredTypeOptionId\(typeof\(PocoMapperCollection\), ""(?<name>[^""]*)""\)\]");
        var option = Regex.Match(generated, @"\[TypeOption\(typeof\(PocoMapperCollection\), ""(?<name>[^""]*)""");
        publication.Success.ShouldBeTrue("the file publishes its option");
        option.Success.ShouldBeTrue();
        publication.Groups["name"].Value.ShouldBe(option.Groups["name"].Value);
        publication.Index.ShouldBeLessThan(generated.IndexOf("namespace Test;", StringComparison.Ordinal));
        Regex.Matches(generated, @"\[assembly: DeclaredTypeOptionId").Count.ShouldBe(1);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "SourceGen")]
    public void TheAssemblyCarriesTheAttributeWithItsCollectionAndNameAndNoId()
    {
        var (compilation, _) = CompilationHelper.RunGenerator(Source);

        var published = compilation.Assembly.GetAttributes()
            .Where(attribute => string.Equals(attribute.AttributeClass?.ToDisplayString(), "Fdw.Collections.Attributes.DeclaredTypeOptionIdAttribute", StringComparison.Ordinal))
            .ToList();

        var attribute = published.ShouldHaveSingleItem();
        (attribute.ConstructorArguments[0].Value as ITypeSymbol)?.ToDisplayString()
            .ShouldBe("Fdw.Data.Abstractions.Mappers.PocoMappers.PocoMapperCollection");
        attribute.ConstructorArguments[1].Value.ShouldBe("PublishedDto");
        attribute.NamedArguments.ShouldBeEmpty("a mapper's Id is derived from its type name, so none is stated");
    }
}
