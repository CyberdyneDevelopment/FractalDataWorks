using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Moq;

namespace Fdw.Services.Data.Graphs.Tests;

/// <summary>The server's choice about case in joins run in memory, as the runner of a test is given it (FDW-8053).</summary>
internal static class JoinChoices
{
    /// <summary>A policy that answers every read with this.</summary>
    /// <param name="answer">The answer, a success or a failed read.</param>
    /// <returns>The policy.</returns>
    public static IInMemoryJoinPolicy Answering(IGenericResult<bool> answer) =>
        Mock.Of<IInMemoryJoinPolicy>(policy => policy.IgnoresCase(It.IsAny<CancellationToken>()) == Task.FromResult(answer));
}
