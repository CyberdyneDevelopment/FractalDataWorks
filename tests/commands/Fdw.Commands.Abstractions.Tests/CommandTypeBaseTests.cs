using Fdw.Commands.Abstractions;

namespace Fdw.Commands.Abstractions.Tests;

public sealed class CommandTypeBaseTests
{
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void ConstructorInitializesPropertiesCorrectly()
    {
        // Arrange
        var category = new TestCommandCategory();
        var translators = new List<ITranslatorType> { Mock.Of<ITranslatorType>() };

        // Act
        var commandType = new TestCommandType(
            name: "SqlQuery",
            description: "SQL query command",
            category: category,
            supportedTranslators: translators,
            supportsBatching: true,
            supportsPipelining: true,
            maxBatchSize: 100);
        commandType.Name.ShouldBe("SqlQuery");
        // An option that states no description has an empty one (FDW-3499)
        commandType.Description.ShouldBe(string.Empty);
        commandType.CommandCategory.ShouldBe(category);
        commandType.SupportedTranslators.ShouldBe(translators);
        commandType.SupportsBatching.ShouldBeTrue();
        commandType.SupportsPipelining.ShouldBeTrue();
        commandType.MaxBatchSize.ShouldBe(100);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void ConstructorUsesDefaultBatchingValues()
    {
        // Arrange
        var category = new TestCommandCategory();
        var translators = new List<ITranslatorType>();

        // Act
        var commandType = new TestCommandType(
            name: "Simple",
            description: "Simple command",
            category: category,
            supportedTranslators: translators);

        // Assert
        commandType.SupportsBatching.ShouldBeFalse();
        commandType.SupportsPipelining.ShouldBeFalse();
        commandType.MaxBatchSize.ShouldBe(1);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void ConstructorHandlesEmptyTranslatorList()
    {
        // Arrange
        var category = new TestCommandCategory();
        var translators = new List<ITranslatorType>();

        // Act
        var commandType = new TestCommandType(
            name: "NoTranslators",
            description: "Command with no translators",
            category: category,
            supportedTranslators: translators);

        // Assert
        commandType.SupportedTranslators.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void ConstructorHandlesMultipleTranslators()
    {
        // Arrange
        var category = new TestCommandCategory();
        var translators = new List<ITranslatorType>
        {
            Mock.Of<ITranslatorType>(),
            Mock.Of<ITranslatorType>(),
            Mock.Of<ITranslatorType>()
        };

        // Act
        var commandType = new TestCommandType(
            name: "MultiTranslator",
            description: "Command with multiple translators",
            category: category,
            supportedTranslators: translators);

        // Assert
        commandType.SupportedTranslators.Count.ShouldBe(3);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void CommandInterfaceTypeReturnsGenericCommandByDefault()
    {
        // Arrange
        var category = new TestCommandCategory();
        var translators = new List<ITranslatorType>();

        // Act
        var commandType = new TestCommandType(
            name: "Default",
            description: "Default interface type",
            category: category,
            supportedTranslators: translators);

        // Assert
        commandType.CommandInterfaceType.ShouldBe(typeof(IGenericCommand));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void ConstructorHandlesMaxBatchSizeZero()
    {
        // Arrange
        var category = new TestCommandCategory();
        var translators = new List<ITranslatorType>();

        // Act
        var commandType = new TestCommandType(
            name: "ZeroBatch",
            description: "Zero batch size",
            category: category,
            supportedTranslators: translators,
            supportsBatching: false,
            supportsPipelining: false,
            maxBatchSize: 0);

        // Assert
        commandType.MaxBatchSize.ShouldBe(0);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void ConstructorHandlesLargeMaxBatchSize()
    {
        // Arrange
        var category = new TestCommandCategory();
        var translators = new List<ITranslatorType>();

        // Act
        var commandType = new TestCommandType(
            name: "LargeBatch",
            description: "Large batch size",
            category: category,
            supportedTranslators: translators,
            supportsBatching: true,
            supportsPipelining: true,
            maxBatchSize: 10000);

        // Assert
        commandType.MaxBatchSize.ShouldBe(10000);
    }

    [ExcludeFromCodeCoverage]
    private sealed class TestCommandType : CommandTypeBase
    {
        public TestCommandType(
            string name,
            string description,
            IGenericCommandCategory category,
            IReadOnlyCollection<ITranslatorType> supportedTranslators,
            bool supportsBatching = false,
            bool supportsPipelining = false,
            int maxBatchSize = 1)
            : base(name, description, supportedTranslators, supportsBatching, supportsPipelining, maxBatchSize)
        {
            CommandCategory = category;
        }

        public override IGenericCommandCategory CommandCategory { get; }
    }

    [ExcludeFromCodeCoverage]
    private sealed class TestCommandCategory : CommandCategoryBase
    {
        public TestCommandCategory()
            : base("Test", false, false, false, false, 50)
        {
        }
    }

}
