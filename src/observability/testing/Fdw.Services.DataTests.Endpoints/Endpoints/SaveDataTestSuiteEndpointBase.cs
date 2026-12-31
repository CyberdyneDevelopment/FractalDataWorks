using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Services.DataTests;
using Fdw.Services.DataTests.Clients.Models;
using Fdw.Services.DataTests.Configuration;
using Fdw.Web.RestEndpoints.ErrorMapping;

namespace Fdw.Services.DataTests.Endpoints;

/// <summary>Saves a data test suite under its name and answers with the steps no keyword reads.</summary>
public abstract class SaveDataTestSuiteEndpointBase : Endpoint<SaveDataTestSuiteRequest, SaveDataTestSuiteResponse>
{
    private readonly IDataTestSuiteConfigurationProvider _suites;

    /// <summary>Initializes a new instance of the <see cref="SaveDataTestSuiteEndpointBase"/> class.</summary>
    /// <param name="suites">The saved suites.</param>
    protected SaveDataTestSuiteEndpointBase(IDataTestSuiteConfigurationProvider suites)
    {
        _suites = suites;
    }

    /// <summary>Gets the policy the route requires.</summary>
    protected virtual string WritePolicy => "datatests:write";

    /// <inheritdoc/>
    public override void Configure()
    {
        Post("/data-tests/suites/{Name}");
#if DEVELOP
        AllowAnonymous();
#else
        Policies(WritePolicy);
#endif
        Summary(s =>
        {
            s.Summary = "Save a data test suite";
            s.Description = "Creates the suite of that name, or writes a new version of it. A step no keyword reads does not refuse the save; the answer lists each with its scenario, line and reason. Text that is not Gherkin is refused.";
        });
    }

    /// <inheritdoc/>
    public override async Task HandleAsync(SaveDataTestSuiteRequest req, CancellationToken ct)
    {
        var saved = await _suites.SaveSuite(
            new DataTestSuiteImplementationConfiguration
            {
                Name = req.Name,
                Owner = req.Owner,
                Language = req.Language,
                FeatureText = req.FeatureText,
                Tags = [.. req.Tags.Select(tag => new DataTestSuiteTagConfiguration { Name = tag })],
            },
            ct).ConfigureAwait(false);
        if (!saved.HasSucceeded(out var savedValue) || savedValue is not { } undefined)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(saved, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync(
            new SaveDataTestSuiteResponse
            {
                Name = req.Name,
                UndefinedSteps =
                [
                    .. undefined.Select(step => new DataTestUndefinedStepResponse
                    {
                        Scenario = step.Scenario,
                        Line = step.Line,
                        Text = step.Text,
                        Reason = step.Reason,
                    }),
                ],
            },
            ct).ConfigureAwait(false);
    }
}
