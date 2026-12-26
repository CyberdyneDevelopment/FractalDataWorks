using System;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>Steps of ConnectionsThatServeAPurpose.feature (FDW-10801).</summary>
[Binding]
internal sealed class PurposedConnectionSteps
{
    internal const string Persons =
        "(a person who may write data stores|the tenant administrator|a data engineer of the global tenant|a data engineer|the platform administrator)";

    private readonly ScenarioState _state;
    private readonly PurposedConnectionState _purposed;

    public PurposedConnectionSteps(ScenarioState state, PurposedConnectionState purposed)
    {
        _state = state;
        _purposed = purposed;
    }

    [Given("an abstract data store")]
    public async Task AbstractStore()
    {
        _purposed.Store = AbstractDataStoreCalls.NewName();
        _state.Person = Permission.TenantAdministrator;
        Expect(201, await AbstractDataStoreCalls.Create(_state, AbstractDataStoreCalls.Body(_purposed.Made, "Table", null), CancellationToken.None).ConfigureAwait(false));
    }

    [Given("a data store on the connection {word}")]
    public async Task StoreOn(string connection)
    {
        _purposed.Store = AbstractDataStoreCalls.NewName();
        Expect(201, await PurposedConnectionCalls.Make(_state, Permission.TenantAdministrator, _purposed.Made, connection, CancellationToken.None).ConfigureAwait(false));
    }

    [Given("the platform administrator grants the connection {word} for document records")]
    public async Task Grant(string connection)
    {
        var tenant = await AppSwitchCalls.TenantId(_state, CancellationToken.None).ConfigureAwait(false);
        Expect(201, await PurposedConnectionCalls.Grant(_state, tenant, connection, CancellationToken.None).ConfigureAwait(false));
        _purposed.Granted = (connection, tenant);
    }

    [When("^" + Persons + " makes a data store on the connection (\\w+)$")]
    public async Task Make(string person, string connection)
    {
        _purposed.Store = AbstractDataStoreCalls.NewName();
        _state.Last = await PurposedConnectionCalls.Make(_state, Person(person), _purposed.Made, connection, CancellationToken.None).ConfigureAwait(false);
    }

    [When("^" + Persons + " connects the data store to the connection (\\w+)$")]
    public async Task Connect(string person, string connection) =>
        _state.Last = await PurposedConnectionCalls.Connect(_state, Person(person), _purposed.Made, connection, CancellationToken.None).ConfigureAwait(false);

    [When("^" + Persons + " reads the schema of the connection (\\w+)$")]
    public async Task ReadSchema(string person, string connection) =>
        _state.Last = await PurposedConnectionCalls.ReadSchema(_state, Person(person), connection, CancellationToken.None).ConfigureAwait(false);

    [When("^" + Persons + " makes a table of the connection (\\w+)$")]
    public async Task MakeTable(string person, string connection) =>
        _state.Last = await PurposedConnectionCalls.MakeTable(_state, Person(person), connection, CancellationToken.None).ConfigureAwait(false);

    [When("^" + Persons + " previews a container of the data store$")]
    public async Task Preview(string person) =>
        _state.Last = await PurposedConnectionCalls.Preview(_state, Person(person), _purposed.Made, CancellationToken.None).ConfigureAwait(false);

    [When("^" + Persons + " discovers the tables of the data store$")]
    public async Task Discover(string person) =>
        _state.Last = await PurposedConnectionCalls.Discover(_state, Person(person), _purposed.Made, CancellationToken.None).ConfigureAwait(false);

    [When("^" + Persons + " saves a new path of the data store$")]
    public async Task SavePath(string person) =>
        _state.Last = await PurposedConnectionCalls.SavePath(_state, Person(person), _purposed.Made, CancellationToken.None).ConfigureAwait(false);

    private static void Expect(int status, Answer answer) => answer.Status.ShouldBe(status, answer.Body);

    internal static Permission Person(string words) => words switch
    {
        "a person who may write data stores" => Permission.Promote,
        "the tenant administrator" => Permission.TenantAdministrator,
        "a data engineer" => Permission.Maintain,
        "a data engineer of the global tenant" => Permission.MaintainGlobal,
        "the platform administrator" => PurposedConnectionCalls.Administrator,
        _ => throw new ArgumentOutOfRangeException(nameof(words), words, "The scenario asks as a person these steps do not know."),
    };
}
