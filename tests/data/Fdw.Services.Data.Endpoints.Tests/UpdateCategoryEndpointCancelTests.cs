using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data.Endpoints.Tests;

/// <summary>
/// FDW-7096: a category update whose caller cancelled any of its reads or its save is answered as that cancel (HTTP 499): not a 404, not a
/// "not found" after the tree was read, and not a saved category that cannot be read back. FDW-7079 made the read of the stored category pass a
/// cancel up instead of answering ConfigurationNotFound.
/// </summary>
public sealed class UpdateCategoryEndpointCancelTests
{
    private sealed class Probe(ICategoryConfigurationProvider categories)
        : UpdateCategoryEndpointBase(NullLogger<UpdateCategoryEndpointBase>.Instance, categories);

    private static async Task<int> Answer(CategoryStore store)
    {
        var endpoint = Factory.Create<Probe>(store.Provider.Object);

        await endpoint.HandleAsync(CategoryStore.Rename(), CancellationToken.None);

        return endpoint.HttpContext.Response.StatusCode;
    }

    [Fact]
    public async Task ACancelledReadOfTheTreeToFindTheCategoryIsAnswered499NotNotFound()
    {
        var store = new CategoryStore { CancelledTreeRead = 1 };

        (await Answer(store)).ShouldBe(CancelledResult.HttpStatus);
        store.Saves.ShouldBe(0);
    }

    [Fact]
    public async Task ACancelledReadOfTheTreeToCheckTheMoveIsAnswered499()
    {
        var store = new CategoryStore { CancelledTreeRead = 2 };

        (await Answer(store)).ShouldBe(CancelledResult.HttpStatus);
        store.Saves.ShouldBe(0);
    }

    [Fact]
    public async Task ACancelledReadOfTheStoredCategoryIsAnswered499NotConfigurationNotFound()
    {
        var store = new CategoryStore { StoredRead = Cancels.Of<ICategoryImplementationConfiguration>() };

        (await Answer(store)).ShouldBe(CancelledResult.HttpStatus);
        store.Saves.ShouldBe(0);
    }

    [Fact]
    public async Task ACancelledSaveIsAnswered499()
    {
        var store = new CategoryStore { Save = Cancels.Plain() };

        (await Answer(store)).ShouldBe(CancelledResult.HttpStatus);
        store.Saves.ShouldBe(1);
    }

    [Fact]
    public async Task ACancelledReadBackAfterTheSaveIsAnswered499NotSavedButUnreadable()
    {
        var store = new CategoryStore { CancelledTreeRead = 3 };

        (await Answer(store)).ShouldBe(CancelledResult.HttpStatus);
        store.Saves.ShouldBe(1);
    }
}
