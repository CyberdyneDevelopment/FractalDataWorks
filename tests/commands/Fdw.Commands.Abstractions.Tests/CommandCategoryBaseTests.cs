using Fdw.Commands.Abstractions;

namespace Fdw.Commands.Abstractions.Tests;

public sealed class CommandCategoryBaseTests
{

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void ConstructorUsesDefaultExecutionPriority()
    {
        // Arrange & Act
        var category = new TestCommandCategory(
            name: "Mutation",
            requiresTransaction: true,
            supportsStreaming: false,
            isCacheable: false,
            isMutation: true);

        // Assert
        category.ExecutionPriority.ShouldBe(50);
    }

    [ExcludeFromCodeCoverage]
    private sealed class TestCommandCategory : CommandCategoryBase
    {
        public TestCommandCategory(
            string name,
            bool requiresTransaction,
            bool supportsStreaming,
            bool isCacheable,
            bool isMutation,
            int executionPriority = 50)
            : base(name, requiresTransaction, supportsStreaming, isCacheable, isMutation, executionPriority)
        {
        }
    }
}
