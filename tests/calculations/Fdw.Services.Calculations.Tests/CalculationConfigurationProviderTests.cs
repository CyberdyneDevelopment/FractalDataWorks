using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Abstractions;
using Fdw.Commands.Data.Abstractions;
using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Calculations.Configuration;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Calculations.Tests;

/// <summary>
/// Proves a read through <see cref="CalculationConfigurationProvider"/> composes the FULL calculation:
/// the domain row names the implementation, the registered implementation provider reads its own row,
/// and the child cascade fills Inputs and Steps→{Fields, Operands} (recursive, joined on the owner's
/// RowId). Only <see cref="IConfigurationGateway"/> is faked.
/// </summary>
[Trait("Priority", "P1")]
[Trait("Category", "DataIntegrity")]
public class CalculationConfigurationProviderTests
{
    private static readonly Guid EntityId = Guid.NewGuid();
    private static readonly Guid StepId = Guid.NewGuid();

    [Fact]
    public async Task GetComposesTheImplementationWithItsInputsStepsFieldsAndOperands()
    {
        var gateway = new AggregateGateway();
        var domain = new CalculationConfigurationProvider(
            NullLogger<CalculationConfigurationProvider>.Instance,
            GatewayProviderFor(gateway),
            "PlatformConfiguration", "calc", "CalculationEntity", new Fdw.Services.Configuration.UnavailablePlacement(),
            TestSupport.DescriptionDoubles.Writer(), TestSupport.DescriptionDoubles.Reader(), TestSupport.DescriptionDoubles.Queries());

        // Registered exactly as DefaultCalculationServiceType registers it.
        domain.Register("Windowed", new WindowedCalculationConfigurationProvider(
            NullLogger<WindowedCalculationConfigurationProvider>.Instance,
            GatewayProviderFor(gateway),
            "PlatformConfiguration", "calc", "WindowedCalculationConfiguration"));

        var result = await domain.Get(EntityId, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        var windowed = result.Value.ShouldBeOfType<WindowedCalculationConfiguration>();
        windowed.TargetField.ShouldBe("WeightLbs");
        windowed.Inputs.Count.ShouldBe(2);
        windowed.Steps.Count.ShouldBe(1);
        windowed.Steps[0].Fields.Count.ShouldBe(2);
        windowed.Steps[0].Operands.Count.ShouldBe(1);

        // The domain row is what names the member; the implementation carries the rest.
        windowed.Name.ShouldBe("Calc1");
        windowed.Implementation.ShouldBe("Windowed");
    }

    private sealed class AggregateGateway : IConfigurationGateway
    {
        /// <summary>The connection this fake stands in for.</summary>
        public string ConnectionName => "PlatformConfiguration";

        /// <summary>Targets this fake was asked to invalidate, in call order.</summary>
        public List<DataStoreTarget> Invalidated { get; } = [];

        public void InvalidateCachedResults(DataStoreTarget target) => Invalidated.Add(target);

        private readonly IReadOnlyList<IDataStore> _stores;
        private readonly List<CalculationEntityDomainConfiguration> _rows;
        private readonly List<WindowedCalculationInputConfiguration> _inputs;
        private readonly List<WindowedCalculationStepConfiguration> _steps;
        private readonly List<WindowedCalculationStepFieldConfiguration> _fields;
        private readonly List<WindowedCalculationStepOperandConfiguration> _operands;
        private readonly List<WindowedCalculationConfiguration> _windowed;

        public AggregateGateway()
        {
            _rows =
            [
                new CalculationEntityDomainConfiguration
                {
                    Id = EntityId, Name = "Calc1", Domain = "CalculationEntity", Implementation = "Windowed",
                }
            ];
            _inputs =
            [
                new WindowedCalculationInputConfiguration { Id = Guid.NewGuid(), InputAlias = "A", InputKind = "DataSet", Ordinal = 0 },
                new WindowedCalculationInputConfiguration { Id = Guid.NewGuid(), InputAlias = "B", InputKind = "DataSet", Ordinal = 1 }
            ];
            _steps = [new WindowedCalculationStepConfiguration { Id = StepId, Name = "Step1", OperationType = "Add", OutputAlias = "S1" }];
            _fields =
            [
                new WindowedCalculationStepFieldConfiguration { Id = Guid.NewGuid(), StepFieldRole = "GroupBy", Ordinal = 0 },
                new WindowedCalculationStepFieldConfiguration { Id = Guid.NewGuid(), StepFieldRole = "OrderBy", Ordinal = 1 }
            ];
            _operands = [new WindowedCalculationStepOperandConfiguration { Id = Guid.NewGuid(), Name = "op1", OperandType = "Input", InputAlias = "A" }];
            _windowed =
            [
                new WindowedCalculationConfiguration
                {
                    Id = EntityId, TargetField = "WeightLbs", WindowFunction = "Sum",
                }
            ];
            _stores = [BuildTree()];

            // FDW-4254: a read by durable id is the set read of one, so the store answers with rows as columns, a physical RowId on each and the
            // RowId of the row each hangs from: the entity, its implementation, and the inputs and steps of that, the fields and operands of a step.
            Rows["CalculationEntity"] = [Row(1, ("Id", EntityId), ("Name", "Calc1"))];
            Rows["WindowedCalculationConfiguration"] = [Row(11, ("CalculationEntityRowId", 1), ("Id", EntityId), ("TargetField", "WeightLbs"), ("WindowFunction", "Sum"))];
            Rows["WindowedCalculationInput"] = [.. _inputs.Select((i, n) => Row(21 + n, ("WindowedCalculationConfigurationRowId", 11), ("Id", i.Id), ("InputAlias", i.InputAlias), ("InputKind", i.InputKind), ("Ordinal", i.Ordinal)))];
            Rows["WindowedCalculationStep"] = [.. _steps.Select((st, n) => Row(31 + n, ("WindowedCalculationConfigurationRowId", 11), ("Id", st.Id), ("Name", st.Name), ("OperationType", st.OperationType), ("OutputAlias", st.OutputAlias)))];
            Rows["WindowedCalculationStepField"] = [.. _fields.Select((f, n) => Row(41 + n, ("WindowedCalculationStepRowId", 31), ("Id", f.Id), ("StepFieldRole", f.StepFieldRole), ("Ordinal", f.Ordinal)))];
            Rows["WindowedCalculationStepOperand"] = [.. _operands.Select((o, n) => Row(51 + n, ("WindowedCalculationStepRowId", 31), ("Id", o.Id), ("Name", o.Name), ("OperandType", o.OperandType), ("InputAlias", o.InputAlias)))];
        }

        private Dictionary<string, List<Dictionary<string, object?>>> Rows { get; } = new(StringComparer.Ordinal);

        private static Dictionary<string, object?> Row(int rowId, params (string Column, object? Value)[] columns)
        {
            var row = new Dictionary<string, object?>(StringComparer.Ordinal) { ["RowId"] = rowId };
            foreach (var (column, value) in columns)
                row[column] = value;

            return row;
        }

        // A row is selected when every In condition names a column it holds the value of, as a store compares them.
        private static bool Selected(IDataCommand command, Dictionary<string, object?> row)
        {
            if (command is not IQueryCommand { Filter.Root: { } root })
                return true;

            return Conditions(root)
                .Where(c => string.Equals(c.Operator.SqlOperator, "IN", StringComparison.Ordinal) && c.Value is System.Collections.IEnumerable and not string)
                .All(c => row.TryGetValue(c.PropertyName, out var value)
                          && ((System.Collections.IEnumerable)c.Value!).Cast<object?>().Any(wanted => string.Equals(Text(wanted), Text(value), StringComparison.Ordinal)));
        }

        private static string Text(object? value) => Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;

        private static IEnumerable<global::Fdw.Data.Abstractions.FilterCondition> Conditions(global::Fdw.Data.Abstractions.IFilterNode node)
        {
            if (node is global::Fdw.Data.Abstractions.FilterCondition condition)
            {
                yield return condition;
                yield break;
            }

            if (node is global::Fdw.Data.FilterGroup group)
            {
                foreach (var nested in group.Nodes.SelectMany(Conditions))
                    yield return nested;
            }
        }

        public IReadOnlyList<IDataStore> DataStores => _stores;

        /// <inheritdoc/>
        public Guid? SystemContextTenant => null;

        /// <inheritdoc/>
        public Guid? ActiveTenant => null;

        public Task<IGenericResult<T>> Execute<T>(IDataCommand command, DataStoreTarget target, bool useCache, CancellationToken cancellationToken = default)
            => Execute<T>(command, target, cancellationToken);

        public Task<IGenericResult<T>> Execute<T>(IDataCommand command, DataStoreTarget target, CancellationToken cancellationToken = default)
        {
            if (typeof(T) == typeof(IEnumerable<CalculationEntityDomainConfiguration>))
                return Task.FromResult(GenericResult<T>.Success((T)(object)_rows.AsEnumerable()));
            if (typeof(T) == typeof(IEnumerable<WindowedCalculationConfiguration>))
                return Task.FromResult(GenericResult<T>.Success((T)(object)_windowed.AsEnumerable()));
            if (typeof(T) == typeof(IEnumerable<Dictionary<string, object?>>))
            {
                var held = Rows.GetValueOrDefault(target.Container) ?? [];
                var selected = held.Where(row => Selected(command, row)).Select(row => new Dictionary<string, object?>(row, StringComparer.Ordinal)).ToList();
                return Task.FromResult(GenericResult<T>.Success((T)(object)selected));
            }

            return Task.FromResult(GenericResult<T>.Success((T)(object)Array.Empty<object>().AsEnumerable()));
        }

        public Task<IGenericResult<IEnumerable<object>>> Execute(IDataCommand command, DataStoreTarget target, Type rowType, CancellationToken cancellationToken = default)
        {
            if (rowType == typeof(WindowedCalculationInputConfiguration))
                return Task.FromResult(GenericResult<IEnumerable<object>>.Success(_inputs.Cast<object>()));
            if (rowType == typeof(WindowedCalculationStepConfiguration))
                return Task.FromResult(GenericResult<IEnumerable<object>>.Success(_steps.Cast<object>()));
            if (rowType == typeof(WindowedCalculationStepFieldConfiguration))
                return Task.FromResult(GenericResult<IEnumerable<object>>.Success(_fields.Cast<object>()));
            if (rowType == typeof(WindowedCalculationStepOperandConfiguration))
                return Task.FromResult(GenericResult<IEnumerable<object>>.Success(_operands.Cast<object>()));
            return Task.FromResult(GenericResult<IEnumerable<object>>.Success(Enumerable.Empty<object>()));
        }

        public Task<IGenericResult> Execute(IDataCommand command, DataStoreTarget target, CancellationToken cancellationToken = default)
            => Task.FromResult<IGenericResult>(GenericResult.Success());

        public Task<IGenericResult<T>> Execute<T>(IDataCommand command, DataSetTarget target, CancellationToken cancellationToken = default)
            => Task.FromResult(GenericResult<T>.Failure(new GenericMessage("DataSet routing not used in this test")));

        public Task<IGenericResult<Fdw.Data.RowSources.Abstractions.IRecordSource<Fdw.Data.RowSources.Abstractions.DataRecord>>> OpenRecordSource(IDataCommand command, DataStoreTarget target, CancellationToken cancellationToken = default)
            => throw new System.NotImplementedException();


        public Task<IGenericResult<Fdw.Data.RowSources.Abstractions.IRecordSource<Fdw.Data.RowSources.Abstractions.DataRecord>>> OpenRecordSource(IDataCommand command, DataSetTarget target, CancellationToken cancellationToken = default)
            => throw new System.NotImplementedException();

        public Task<IGenericResult<IDataGatewayTransaction>> BeginTransaction(string connectionName, CancellationToken cancellationToken = default)
            => Task.FromResult(GenericResult<IDataGatewayTransaction>.Failure(new GenericMessage("Transactions not used in this test")));

        public Task<IGenericResult<T>> Execute<T>(IVectorizedDataCommand<T> command, DataStoreTarget target, CancellationToken cancellationToken = default)
            => Task.FromResult(GenericResult<T>.Failure(new GenericMessage("Vectorized commands not used in this test")));

        private static IDataStore BuildTree()
        {
            // The domain container the implementation row joins back to.
            var entityContainer = Container("CalculationEntity",
                [Key("Physical", "PK_CalculationEntity", "RowId", null), Key("Logical", "AK_CalculationEntity", "Id", null)]);

            // The implementation container: it carries the outbound Foreign key to its domain, and its
            // own keys, because it is the owner the children hang from.
            var windowedContainer = Container("WindowedCalculationConfiguration",
            [
                Key("Foreign", "FK_WindowedCalculationConfiguration_CalculationEntity", "CalculationEntityRowId", entityContainer),
                Key("Physical", "PK_WindowedCalculationConfiguration", "RowId", null),
                Key("Logical", "AK_WindowedCalculation", "Id", null)
            ]);

            // The implementation owns its inputs and steps, each held by the implementation's RowId, as
            // calc.WindowedCalculationInput / calc.WindowedCalculationStep declare (FDW-944).
            var inputContainer = Container("WindowedCalculationInput",
            [
                Key("Foreign", "FK_WindowedCalculationInput_WindowedCalculationConfiguration", "WindowedCalculationConfigurationRowId", windowedContainer),
                Key("Physical", "PK_WindowedCalculationInput", "RowId", null),
                Key("Logical", "AK_WindowedCalculationInput", "Id", null)
            ]);

            // The step owns its fields and operands, so the child read resolves its Physical (RowId)
            // and Logical (Id) key columns from metadata to build the join — it needs both.
            var stepContainer = Container("WindowedCalculationStep",
            [
                Key("Foreign", "FK_WindowedCalculationStep_WindowedCalculationConfiguration", "WindowedCalculationConfigurationRowId", windowedContainer),
                Key("Physical", "PK_WindowedCalculationStep", "RowId", null),
                Key("Logical", "AK_WindowedCalculationStep", "Id", null)
            ]);
            var fieldContainer = Container("WindowedCalculationStepField",
                [Key("Foreign", "FK_WindowedCalculationStepField_WindowedCalculationStep", "WindowedCalculationStepRowId", stepContainer)]);
            var operandContainer = Container("WindowedCalculationStepOperand",
                [Key("Foreign", "FK_WindowedCalculationStepOperand_WindowedCalculationStep", "WindowedCalculationStepRowId", stepContainer)]);

            var containers = new List<IDataContainer>
            { entityContainer, windowedContainer, inputContainer, stepContainer, fieldContainer, operandContainer };

            // Each container lists the Foreign keys that reference it, as ConfigurationDb's calc.* DDL
            // declares them: an owner is found only through these.
            foreach (var owner in containers)
            {
                IReadOnlyList<ReferencingKeyBinding> referencing =
                [
                    .. containers.SelectMany(child => child.Keys
                        .Where(k => ReferenceEquals(k.ReferencedContainer, owner))
                        .Select(k => new ReferencingKeyBinding(k, child))),
                ];
                Mock.Get(owner).Setup(x => x.ReferencingKeys).Returns(
                    GenericResult<IReadOnlyList<ReferencingKeyBinding>>.Success(referencing));
            }

            var path = new Mock<IDataNodePath>();
            path.Setup(p => p.Name).Returns("calc");
            path.Setup(p => p.Containers).Returns(containers);
            path.Setup(p => p.Container(It.IsAny<string>())).Returns((string n) =>
            {
                var c = containers.FirstOrDefault(x => string.Equals(x.Name, n, StringComparison.Ordinal));
                return c is null ? GenericResult<IDataContainer>.Failure(new GenericMessage("nf")) : GenericResult<IDataContainer>.Success(c);
            });
            foreach (var c in containers)
                Mock.Get(c).Setup(x => x.Parent).Returns(path.Object);

            var store = new Mock<IDataStore>();
            store.Setup(s => s.Name).Returns("PlatformConfiguration");
            store.Setup(s => s.Paths).Returns(new List<IDataNodePath> { path.Object });
            store.Setup(s => s.Path(It.IsAny<string>())).Returns((string n) =>
                string.Equals(n, "calc", StringComparison.Ordinal)
                    ? GenericResult<IDataNodePath>.Success(path.Object)
                    : GenericResult<IDataNodePath>.Failure(new GenericMessage("nf")));
            return store.Object;
        }

        private static IDataContainer Container(string name, IReadOnlyList<IContainerKey>? keys)
        {
            var c = new Mock<IDataContainer>();
            c.Setup(x => x.Name).Returns(name);
            c.Setup(x => x.Keys).Returns(keys ?? new List<IContainerKey>());
            c.Setup(x => x.Nodes).Returns(new List<IDataNode>());
            c.Setup(x => x.ReferencingKeys).Returns(
                GenericResult<IReadOnlyList<ReferencingKeyBinding>>.Success(new List<ReferencingKeyBinding>()));
            return c.Object;
        }

        private static IContainerKey Key(string keyType, string keyName, string localField, IDataContainer? referenced)
        {
            var field = new Mock<global::Fdw.Data.Abstractions.IDataField>();
            field.Setup(f => f.Name).Returns(localField);
            var keyField = new Mock<IContainerKeyField>();
            keyField.Setup(k => k.LocalField).Returns(field.Object);

            // A Foreign key holds its owner's Physical key (RowId).
            if (referenced is not null)
            {
                var referencedField = new Mock<global::Fdw.Data.Abstractions.IDataField>();
                referencedField.Setup(f => f.Name).Returns("RowId");
                keyField.Setup(k => k.ReferencedField).Returns(referencedField.Object);
            }

            global::Fdw.Data.Abstractions.KeyTypeBase kt = keyType switch
            {
                "Foreign" => new global::Fdw.Data.Abstractions.ForeignKeyType(),
                "Physical" => new global::Fdw.Data.Abstractions.PhysicalKeyType(),
                "Logical" => new global::Fdw.Data.Abstractions.LogicalKeyType(),
                _ => throw new ArgumentOutOfRangeException(nameof(keyType), keyType, "unsupported key type in test")
            };
            var key = new Mock<IContainerKey>();
            key.Setup(k => k.KeyType).Returns(kt);
            key.Setup(k => k.KeyName).Returns(keyName);
            key.Setup(k => k.KeyFields).Returns(new List<IContainerKeyField> { keyField.Object });
            key.Setup(k => k.ReferencedContainer).Returns(referenced);
            return key.Object;
        }

        // The fixture addresses every call; a gateway's generic command surface carries no address,
        // so nothing here routes one and reaching these would be the test lying about the seam.
        string IPlatformService.Id => "AggregateGateway";

        string IPlatformService.ServiceType => "DataGateway";

        bool IPlatformService.IsAvailable => true;

        Task<IGenericResult<T>> IGenericService.Execute<T>(IGenericCommand command, CancellationToken cancellationToken)
            => throw new NotSupportedException("This fixture routes by target, never by a bare command.");

        Task<IGenericResult> IGenericService.Execute(IGenericCommand command, CancellationToken cancellationToken)
            => throw new NotSupportedException("This fixture routes by target, never by a bare command.");
    }

    private static AnyConnectionGateways GatewayProviderFor(IConfigurationGateway gateway)
        => new AnyConnectionGateways(gateway);

    private sealed class AnyConnectionGateways : IConfigurationGatewayProvider
    {
        private readonly IConfigurationGateway _gateway;

        public AnyConnectionGateways(IConfigurationGateway gateway) => _gateway = gateway;

        public int KeyChunkSize => 1000;

        public IGenericResult<IConfigurationGateway> Get(string connectionName)
            => GenericResult<IConfigurationGateway>.Success(_gateway);

        public IGenericResult Register(IConfigurationGateway gateway) => GenericResult.Success();
    }
}
