using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>
/// The steps of ConcurrentConfigurationWrites.feature (FDW-9487). Each round sends its writes together and waits for every answer, so they reach the host at the
/// same time. Every call is the promotion person's (Permission.Promote), who may make workspaces and data sets and promote between them. A data set a round made
/// is put on the promotion state's list, and the promotion hook removes it with the workspaces.
/// </summary>
[Binding]
internal sealed class ConcurrentWriteSteps
{
    private const string Routes = "/api/v1";
    private const string CreateCall = "create";
    private const string PromotionCall = "promotion";
    private const string UpdateCall = "update";
    private const string DeleteCall = "delete";
    private const string KindCall = "kind change";
    private const string KindField = "implementation";
    private const string DataSetKind = "DataSet";
    private const string DescriptionField = "description";
    private const string DisplayNameField = "displayName";
    private const string ReplacedConcurrently = "SERVICES-42025";

    private readonly ScenarioState _state;
    private readonly PromotionState _promotion;
    private readonly ConcurrentWriteState _writes;

    public ConcurrentWriteSteps(ScenarioState state, PromotionState promotion, ConcurrentWriteState writes)
    {
        _state = state;
        _promotion = promotion;
        _writes = writes;
    }

    // The deadlock of round 9: a data set create placed in a workspace beside a promotion that writes that workspace and reads the data set it moves. Half of each
    // round's creates go into the source, which the promotion moves from, and half into the target, which it moves into.
    [When("{int} rounds each promote a data set from the source into the target while {int} data sets are created in the source and the target")]
    public async Task PromoteWhileCreating(int rounds, int creates)
    {
        for (var round = 0; round < rounds; round++)
        {
            var promoted = await MadeDataSet(_promotion.SourceMade).ConfigureAwait(false);
            var calls = new List<Task<ConcurrentWriteState.Written>> { Sent(PromotionCall, promoted.Name, null, Promote(promoted)) };
            for (var create = 0; create < creates; create++)
            {
                var name = NewName();
                calls.Add(Sent(CreateCall, name, null, Create(name, create % 2 == 0 ? _promotion.SourceMade : _promotion.TargetMade)));
            }

            Keep(await Task.WhenAll(calls).ConfigureAwait(false));
        }
    }

    [When("{int} rounds each create one new data set name twice at the same moment")]
    public async Task SameNameTwice(int rounds)
    {
        for (var round = 0; round < rounds; round++)
        {
            var name = NewName();
            var pair = await Task.WhenAll(
                Sent(CreateCall, name, null, Create(name, _promotion.SourceMade)),
                Sent(CreateCall, name, null, Create(name, _promotion.SourceMade))).ConfigureAwait(false);
            Keep(pair);
            _writes.SameNamePairs.Add(pair);
        }
    }

    [When("{int} rounds each update the data set's description while {int} data sets are created, then read the data set")]
    public async Task UpdateWhileCreating(int rounds, int creates)
    {
        var dataSet = _promotion.DataSet ?? throw new InvalidOperationException("The scenario updates the data set before it made one.");
        for (var round = 0; round < rounds; round++)
        {
            var description = $"Round {round} {Guid.NewGuid():N}";
            var update = Sent(UpdateCall, dataSet.Name, description, Update(dataSet.Name, description));
            var calls = new List<Task<ConcurrentWriteState.Written>> { update };
            for (var create = 0; create < creates; create++)
            {
                var name = NewName();
                calls.Add(Sent(CreateCall, name, null, Create(name, _promotion.SourceMade)));
            }

            Keep(await Task.WhenAll(calls).ConfigureAwait(false));
            _writes.UpdateRounds.Add(new ConcurrentWriteState.UpdateRound([await update.ConfigureAwait(false)], await Read(dataSet.Name).ConfigureAwait(false)));
        }
    }

    [When("{int} rounds each send {int} updates of the data set's description at the same moment, then read the data set")]
    public async Task UpdatesTogether(int rounds, int updates)
    {
        var dataSet = _promotion.DataSet ?? throw new InvalidOperationException("The scenario updates the data set before it made one.");
        for (var round = 0; round < rounds; round++)
        {
            var answered = await Task.WhenAll(Enumerable.Range(0, updates)
                .Select(update => $"Round {round} update {update} {Guid.NewGuid():N}")
                .Select(description => Sent(UpdateCall, dataSet.Name, description, Update(dataSet.Name, description)))
                .ToList()).ConfigureAwait(false);
            Keep(answered);
            _writes.UpdateRounds.Add(new ConcurrentWriteState.UpdateRound(answered, await Read(dataSet.Name).ConfigureAwait(false)));
        }
    }

    // Each update states only a display name, a list field of the data set's domain row, so each writes a new version of that row (see the feature's last scenario).
    [When("{int} rounds each send {int} updates of the data set's display name at the same moment, then read the data set")]
    public async Task DisplayNamesTogether(int rounds, int updates)
    {
        var dataSet = _promotion.DataSet ?? throw new InvalidOperationException("The scenario updates the data set before it made one.");
        for (var round = 0; round < rounds; round++)
        {
            var answered = await Task.WhenAll(Enumerable.Range(0, updates)
                .Select(update => $"Round {round} name {update} {Guid.NewGuid():N}")
                .Select(displayName => Sent(UpdateCall, dataSet.Name, displayName, Rename(dataSet.Name, displayName)))
                .ToList()).ConfigureAwait(false);
            Keep(answered);
            _writes.UpdateRounds.Add(new ConcurrentWriteState.UpdateRound(answered, await Read(dataSet.Name).ConfigureAwait(false)));
        }
    }

    // A description update leaves the domain row's list fields (DisplayName, Abbreviation) as they are, so it keeps the row: the update that loses the race to a
    // delete finds its domain row gone when it reads it again in its unit (42025) or before (404). A delete that loses to an update finds the version it read
    // replaced (42025).
    [When("{int} rounds each make a data set in the source, then send an update and a delete of it at the same moment, then read it")]
    public async Task UpdateAgainstDelete(int rounds)
    {
        for (var round = 0; round < rounds; round++)
        {
            var dataSet = await MadeDataSet(_promotion.SourceMade).ConfigureAwait(false);
            var description = $"Round {round} {Guid.NewGuid():N}";
            var answered = await Task.WhenAll(
                Sent(UpdateCall, dataSet.Name, description, Update(dataSet.Name, description)),
                Sent(DeleteCall, dataSet.Name, null, Delete(dataSet.Name))).ConfigureAwait(false);
            Keep(answered);
            var delete = answered.Single(written => string.Equals(written.Call, DeleteCall, StringComparison.Ordinal));
            if (delete.Answer.Status is 200 or 204)
                _promotion.ToDelete.Remove(dataSet);
            _writes.DeleteRounds.Add(new ConcurrentWriteState.DeleteRound(delete, await Read(dataSet.Name).ConfigureAwait(false)));
        }
    }

    // Each data set has one source. A second source in the same data store makes it Compound, so each change writes its domain row in place.
    [When("{int} rounds each make {int} data sets of one source in the source, then add a second source to each at the same moment, then read them")]
    public async Task KindsTogether(int rounds, int dataSets)
    {
        for (var round = 0; round < rounds; round++)
        {
            var made = new List<PromotionState.Made>();
            for (var dataSet = 0; dataSet < dataSets; dataSet++)
                made.Add(await MadeDataSet(_promotion.SourceMade).ConfigureAwait(false));

            var answered = await Task.WhenAll(made.Select(item => Sent(KindCall, item.Name, null, AddSource(item.Name))).ToList()).ConfigureAwait(false);
            Keep(answered);
            foreach (var change in answered)
                _writes.KindChanges.Add(new ConcurrentWriteState.KindChange(change, await Read(change.Name).ConfigureAwait(false)));
        }
    }

    [Then("no answer was 503 or 504 and none carried MSSQL-81000")]
    public void NoDeadlock()
    {
        var deadlocked = _writes.Answers
            .Where(written => written.Answer.Status is 503 or 504 || written.Answer.Body.Contains("MSSQL-81000", StringComparison.Ordinal))
            .ToList();
        Assert.True(deadlocked.Count == 0, $"{deadlocked.Count} of {_writes.Answers.Count} writes answered 503 or 504, or carried MSSQL-81000: {Describe(deadlocked)}");
    }

    [Then("every create answered 201 and every promotion answered 200")]
    public void CreatesAndPromotionsAnswered()
    {
        var wrong = _writes.Answers
            .Where(written => written.Answer.Status != (string.Equals(written.Call, PromotionCall, StringComparison.Ordinal) ? 200 : 201))
            .ToList();
        Assert.True(wrong.Count == 0, $"{wrong.Count} of {_writes.Answers.Count} writes answered otherwise: {Describe(wrong)}");
    }

    [Then("each round answered one 201 and one 409 that says the data set already exists")]
    public void OneCreatedOneRefused()
    {
        Assert.NotEmpty(_writes.SameNamePairs);
        foreach (var pair in _writes.SameNamePairs)
        {
            Assert.Equal(new[] { 201, 409 }, pair.Select(written => written.Answer.Status).Order());
            var refused = pair.Single(written => written.Answer.Status == 409).Answer;
            Assert.Contains("already exists", refused.Body, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("MSSQL", refused.Body, StringComparison.Ordinal);
        }
    }

    [Then("each name reads as the one data set its 201 made")]
    public async Task NameReadsAsMade()
    {
        foreach (var pair in _writes.SameNamePairs)
        {
            var created = pair.Single(written => written.Answer.Status == 201);
            var read = await Read(created.Name).ConfigureAwait(false);
            Assert.True(read.Status == 200, $"Reading {created.Name} answered {read.Status}: {read.Body}");
            Assert.Equal(Id(created.Answer), Id(read));
        }
    }

    [Then("every update answered 200 and the read after it answered the description it wrote")]
    public void ReadAfterUpdate()
    {
        Assert.NotEmpty(_writes.UpdateRounds);
        foreach (var round in _writes.UpdateRounds)
        {
            var update = Assert.Single(round.Updates);
            Assert.True(update.Answer.Status == 200, $"The update answered {update.Answer.Status}: {update.Answer.Body}");
            Assert.Equal(update.Wrote, Text(round.Read, DescriptionField));
        }
    }

    [Then("every delete answered 200, 204 or 409 and every update answered 200, 404 or 409")]
    public void UpdatesAndDeletesAnswered()
    {
        var wrong = _writes.Answers
            .Where(written => string.Equals(written.Call, DeleteCall, StringComparison.Ordinal)
                ? written.Answer.Status is not (200 or 204 or 409)
                : string.Equals(written.Call, UpdateCall, StringComparison.Ordinal) && written.Answer.Status is not (200 or 404 or 409))
            .ToList();
        Assert.True(wrong.Count == 0, $"{wrong.Count} of {_writes.Answers.Count} writes answered otherwise: {Describe(wrong)}");
    }

    [Then("each data set whose delete answered 200 or 204 reads as not found, and each other one reads as found")]
    public void DeletedOrKept()
    {
        Assert.NotEmpty(_writes.DeleteRounds);
        foreach (var round in _writes.DeleteRounds)
        {
            var expected = round.Delete.Answer.Status is 200 or 204 ? 404 : 200;
            Assert.True(round.Read.Status == expected,
                $"{round.Delete.Name}: the delete answered {round.Delete.Answer.Status} and the read after it {round.Read.Status}: {round.Read.Body}");
        }
    }

    // "200 or 409" alone would pass a round whose updates were all refused, so each round must also have one that landed.
    [Then("every update answered 200 or 409, and each round had at least one update that answered 200")]
    public void UpdatesAnswered()
    {
        var updates = _writes.Answers.Where(written => string.Equals(written.Call, UpdateCall, StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(updates);
        var wrong = updates.Where(written => written.Answer.Status is not (200 or 409)).ToList();
        Assert.True(wrong.Count == 0, $"{wrong.Count} of {updates.Count} updates answered neither 200 nor 409: {Describe(wrong)}");

        Assert.NotEmpty(_writes.UpdateRounds);
        var refusedRounds = _writes.UpdateRounds.Where(round => !round.Updates.Any(written => written.Answer.Status == 200)).ToList();
        Assert.True(refusedRounds.Count == 0,
            $"{refusedRounds.Count} of {_writes.UpdateRounds.Count} rounds had no update that answered 200: {string.Join(" || ", refusedRounds.Select(round => Describe(round.Updates)))}");
    }

    // The loser of a display name race read the domain row's version the winner retired, so its retire closes the winner's version and is refused (42025).
    // Rounds whose updates happened not to overlap answer 200 each; over the rounds at least one must have raced, or the scenario proved nothing.
    [Then("every update that answered 409 carries SERVICES-42025, and at least one update of the rounds answered it")]
    public void LosersReplacedConcurrently()
    {
        var refused = _writes.Answers
            .Where(written => string.Equals(written.Call, UpdateCall, StringComparison.Ordinal) && written.Answer.Status == 409)
            .ToList();
        var otherwise = refused.Where(written => !written.Answer.Body.Contains(ReplacedConcurrently, StringComparison.Ordinal)).ToList();
        Assert.True(otherwise.Count == 0, $"{otherwise.Count} of {refused.Count} refused updates did not carry {ReplacedConcurrently}: {Describe(otherwise)}");
        Assert.True(refused.Count > 0,
            $"No update of the {_writes.UpdateRounds.Count} rounds answered 409 {ReplacedConcurrently}, so no round raced the domain row's new version: {Describe(_writes.Answers)}");
    }

    // One winner: the read answers the data set's own durable id (a new version of the domain row keeps the member's Id) and a display name that an update of
    // the round answered 200 for, never one that was refused.
    [Then("each round's read answers the data set's own id and the display name of an update of that round that answered 200")]
    public void ReadIsOneDisplayName()
    {
        var dataSet = _promotion.DataSet ?? throw new InvalidOperationException("The scenario judges the data set's reads before it made one.");
        Assert.NotEmpty(_writes.UpdateRounds);
        foreach (var round in _writes.UpdateRounds)
        {
            Assert.Equal(dataSet.Id, Id(round.Read));
            var landed = round.Updates.Where(written => written.Answer.Status == 200).Select(written => written.Wrote).ToList();
            Assert.True(landed.Count > 0, $"No update of the round answered 200: {Describe(round.Updates)}");
            Assert.Contains(Text(round.Read, DisplayNameField), landed);
        }
    }

    // The updates of a round are applied one after another (each a new version of the data set), so the last that answered 200 is the one the read finds. Which
    // one that is the host decides; it must be one that answered 200, never one that was refused.
    [Then("each round's read answers the description of an update of that round that answered 200")]
    public void ReadIsOneOfTheWrites()
    {
        Assert.NotEmpty(_writes.UpdateRounds);
        foreach (var round in _writes.UpdateRounds)
        {
            var landed = round.Updates.Where(written => written.Answer.Status == 200).Select(written => written.Wrote).ToList();
            Assert.True(landed.Count > 0, $"No update of the round answered 200: {Describe(round.Updates)}");
            Assert.Contains(Text(round.Read, DescriptionField), landed);
        }
    }

    [Then("every kind change answered 200 and its data set reads as a {string} data set")]
    public void KindsChanged(string kind)
    {
        Assert.NotEmpty(_writes.KindChanges);
        var wrong = _writes.KindChanges.Select(change => change.Change).Where(change => change.Answer.Status != 200).ToList();
        Assert.True(wrong.Count == 0, $"{wrong.Count} of {_writes.KindChanges.Count} kind changes answered otherwise: {Describe(wrong)}");
        Assert.All(_writes.KindChanges, change => Assert.Equal(kind, Text(change.Read, KindField)));
    }

    private static string NewName() => $"ScenarioRcsi{Guid.NewGuid():N}"[..28];

    private static async Task<ConcurrentWriteState.Written> Sent(string call, string name, string? wrote, Task<Answer> sending)
        => new(call, name, wrote, await sending.ConfigureAwait(false));

    private static string Describe(IEnumerable<ConcurrentWriteState.Written> writes)
        => string.Join(" | ", writes.Select(written => $"{written.Call} {written.Name}: {written.Answer.Status} {written.Answer.Body}"));

    private static Guid Id(Answer answer)
    {
        using var json = answer.Json();
        return json.RootElement.GetProperty("id").GetGuid();
    }

    private static string? Text(Answer read, string field)
    {
        Assert.True(read.Status == 200, $"Reading the data set answered {read.Status}: {read.Body}");
        using var json = read.Json();
        return json.RootElement.GetProperty(field).GetString();
    }

    // Every data set a round made is removed by the promotion hook; a create that was refused made nothing to remove.
    private void Keep(IEnumerable<ConcurrentWriteState.Written> answered)
    {
        foreach (var written in answered)
        {
            _writes.Answers.Add(written);
            if (string.Equals(written.Call, CreateCall, StringComparison.Ordinal) && written.Answer.Status == 201)
                _promotion.ToDelete.Add(new PromotionState.Made(DataSetKind, written.Name, Id(written.Answer)));
        }
    }

    // A data set made before a round starts, for the round to promote: made alone, so its create is not one of the round's.
    private async Task<PromotionState.Made> MadeDataSet(PromotionState.Workspace owner)
    {
        var name = NewName();
        var created = await Create(name, owner).ConfigureAwait(false);
        Assert.True(created.Status == 201, $"The data set to promote was not made: {created.Status} {created.Body}");
        var made = new PromotionState.Made(DataSetKind, name, Id(created));
        _promotion.ToDelete.Add(made);
        return made;
    }

    private Task<Answer> Create(string name, PromotionState.Workspace owner) => _state.SendAsAsync(
        Permission.Promote, HttpMethod.Post, $"{Routes}/datasets",
        JsonSerializer.Serialize(new
        {
            name,
            version = "1.0",
            owner = new { kind = "Workspace", id = owner.Id },
            fields = new[] { DataSetKindBodies.OrdersFieldBody() },
            keyFields = new[] { DataSetKindBodies.OrdersKeyBody() },
            sources = new[] { DataSetKindBodies.Orders() },
        }),
        CancellationToken.None);

    private Task<Answer> Promote(PromotionState.Made item) => _state.SendAsAsync(
        Permission.Promote, HttpMethod.Post, $"{Routes}/workspaces/{_promotion.SourceMade.Name}/promotions",
        JsonSerializer.Serialize(new { target = _promotion.TargetMade.Name, items = new[] { new { kind = item.Kind, id = item.Id } } }), CancellationToken.None);

    private Task<Answer> Update(string name, string description) => _state.SendAsAsync(
        Permission.Promote, HttpMethod.Patch, $"{Routes}/datasets/{name}", JsonSerializer.Serialize(new { description }), CancellationToken.None);

    private Task<Answer> Rename(string name, string displayName) => _state.SendAsAsync(
        Permission.Promote, HttpMethod.Patch, $"{Routes}/datasets/{name}", JsonSerializer.Serialize(new { displayName }), CancellationToken.None);

    private Task<Answer> AddSource(string name) => _state.SendAsAsync(
        Permission.Promote, HttpMethod.Patch, $"{Routes}/datasets/{name}",
        JsonSerializer.Serialize(new
        {
            sources = new[] { DataSetKindBodies.Orders(), DataSetKindBodies.Customers(DataSetKindBodies.OrdersField) },
            sourceCombination = "Union",
        }),
        CancellationToken.None);

    private Task<Answer> Delete(string name) => _state.SendAsAsync(
        Permission.Promote, HttpMethod.Delete, $"{Routes}/datasets/{name}", null, CancellationToken.None);

    private Task<Answer> Read(string name) => _state.SendAsAsync(
        Permission.Promote, HttpMethod.Get, $"{Routes}/datasets/{name}", null, CancellationToken.None);
}
