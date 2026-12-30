using System;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>Steps of the templates list scenarios (FDW-8857, FDW-8831). The tags and the templates are made on the ETL host; the list is asked of the ETL host or of the API host that forwards to it.</summary>
[Binding]
internal sealed class TemplateListSteps(ScenarioState state, TemplateListState templates)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private Task<Answer> SendToEtl(HttpMethod method, string route, object? body) =>
        state.SendAsync(method, route, body, Cancel, addressVariable: ScenarioHost.EtlAddressVariable);

    private async Task Expect(HttpMethod method, string route, object? body, int status)
    {
        var answer = await SendToEtl(method, route, body).ConfigureAwait(false);
        answer.Status.ShouldBe(status, $"{method} {route} answered {answer.Status}: {answer.Body}");
    }

    [Given("a tag of the person's organization")]
    public async Task MakeTag()
    {
        templates.Tag = "scn-tpl-tag-" + state.Suffix;
        await Expect(HttpMethod.Post, "/tags", TemplateListBodies.Tag(templates.Tag, await HostCalls.OrganizationId(state, Cancel).ConfigureAwait(false)), 201).ConfigureAwait(false);
    }

    // The link route's request (TagLinkRequest) is all route values, but it is a POST endpoint with a request type, which FastEndpoints declares accepts application/json:
    // a POST with no JSON body is answered 415, as in 1.8.0. The console and the data scenarios send an empty object, and so does this step (FDW-9443).
    [Given("a template pipeline that carries the tag")]
    public async Task MakeTaggedTemplate()
    {
        var name = await MakeTemplate("tagged").ConfigureAwait(false);
        await Expect(HttpMethod.Post, $"/tags/{templates.MadeTag}/things/Pipeline/{await PipelineId(name).ConfigureAwait(false)}", new { }, 204).ConfigureAwait(false);
    }

    [Given("a template pipeline that does not carry the tag")]
    public async Task MakeUntaggedTemplate() => await MakeTemplate("untagged").ConfigureAwait(false);

    [When("the person lists the templates that carry the tag")]
    public async Task ListTagged() =>
        templates.Last = await SendToEtl(HttpMethod.Get, $"/pipelines/templates?tag={Uri.EscapeDataString(templates.MadeTag)}", null).ConfigureAwait(false);

    [When("the person lists the templates that carry the tag through the API host")]
    public async Task ListTaggedThroughApi() =>
        templates.Last = await state.SendAsync(HttpMethod.Get, $"/pipelines/templates?tag={Uri.EscapeDataString(templates.MadeTag)}", null, Cancel).ConfigureAwait(false);

    [Then("the templates answer is {int}")]
    public void AnswerIs(int status) => templates.Answered.Status.ShouldBe(status, templates.Answered.Body);

    [Then("the templates list holds the template that carries the tag")]
    public void HoldsTagged() => Listed().ShouldContain(templates.Template("tagged"), templates.Answered.Body);

    [Then("the templates list does not hold the template that does not carry it")]
    public void LacksUntagged() => Listed().ShouldNotContain(templates.Template("untagged"), templates.Answered.Body);

    private async Task<string> MakeTemplate(string role)
    {
        var name = $"scn-tpl-{role}-{state.Suffix}";
        templates.Templates[role] = name;
        await Expect(HttpMethod.Post, "/pipelines/graph", TemplateListBodies.Template(name, await HostCalls.OrganizationId(state, Cancel).ConfigureAwait(false)), 201).ConfigureAwait(false);
        return name;
    }

    private async Task<Guid> PipelineId(string name)
    {
        var read = await SendToEtl(HttpMethod.Post, "/pipelines/get", new { name }).ConfigureAwait(false);
        read.Status.ShouldBe(200, read.Body);
        using var detail = read.Json();
        return detail.RootElement.GetProperty("id").GetGuid();
    }

    private string[] Listed()
    {
        using var page = templates.Answered.Json();
        return [.. page.RootElement.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("name").GetString()!)];
    }
}
