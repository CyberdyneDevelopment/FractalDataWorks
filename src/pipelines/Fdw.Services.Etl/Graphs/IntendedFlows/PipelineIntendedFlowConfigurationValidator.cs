using FluentValidation;
using Fdw.Validation;

namespace Fdw.Services.Etl.Graphs;

/// <summary>
/// The rules of one intended flow of an abstract pipeline (FDW-8724): it states a direction and a target kind of the collections, and the names its kind
/// requires and no others. The kind states which names, so no rule matches a kind's name.
/// </summary>
public sealed class PipelineIntendedFlowConfigurationValidator : FdwConfigurationValidator<PipelineIntendedFlowConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="PipelineIntendedFlowConfigurationValidator"/> class.</summary>
    public PipelineIntendedFlowConfigurationValidator()
    {
        RuleFor(x => x.Direction)
            .Must(direction => !ReferenceEquals(PipelineFlowDirections.ByName(direction), PipelineFlowDirections.NotFound))
            .WithMessage("An intended flow must say whether the pipeline reads or writes its target: a PipelineFlowDirections option");

        RuleFor(x => x.TargetKind)
            .Must(kind => !ReferenceEquals(PipelineFlowTargets.ByName(kind), PipelineFlowTargets.NotFound))
            .WithMessage("An intended flow must say what it names: a PipelineFlowTargets option");

        RuleFor(x => x.Ordinal)
            .GreaterThanOrEqualTo(0)
            .WithMessage("An intended flow's position cannot be negative");

        RuleFor(x => x.DataSetName).MaximumLength(200).WithMessage("A data set name must not exceed 200 characters");
        RuleFor(x => x.DataStoreName).MaximumLength(200).WithMessage("A data store name must not exceed 200 characters");
        RuleFor(x => x.PathName).MaximumLength(200).WithMessage("A path name must not exceed 200 characters");
        RuleFor(x => x.ContainerName).MaximumLength(200).WithMessage("A container name must not exceed 200 characters");

        RuleFor(x => x.DataSetName)
            .NotEmpty().When(x => PipelineFlowTargets.ByName(x.TargetKind).NamesDataSet)
            .WithMessage("An intended flow that names a data set must give its name");
        RuleFor(x => x.DataSetName)
            .Null().When(x => !PipelineFlowTargets.ByName(x.TargetKind).NamesDataSet && !ReferenceEquals(PipelineFlowTargets.ByName(x.TargetKind), PipelineFlowTargets.NotFound))
            .WithMessage("An intended flow of this kind does not name a data set");

        RuleFor(x => x.DataStoreName)
            .NotEmpty().When(x => PipelineFlowTargets.ByName(x.TargetKind).NamesDataStore)
            .WithMessage("An intended flow that names a data store must give its name");
        RuleFor(x => x.DataStoreName)
            .Null().When(x => !PipelineFlowTargets.ByName(x.TargetKind).NamesDataStore && !ReferenceEquals(PipelineFlowTargets.ByName(x.TargetKind), PipelineFlowTargets.NotFound))
            .WithMessage("An intended flow of this kind does not name a data store");

        RuleFor(x => x.PathName)
            .NotEmpty().When(x => PipelineFlowTargets.ByName(x.TargetKind).NamesPath)
            .WithMessage("An intended flow that names a container must give the path it is in");
        RuleFor(x => x.PathName)
            .Null().When(x => !PipelineFlowTargets.ByName(x.TargetKind).NamesPath && !ReferenceEquals(PipelineFlowTargets.ByName(x.TargetKind), PipelineFlowTargets.NotFound))
            .WithMessage("An intended flow of this kind does not name a path");

        RuleFor(x => x.ContainerName)
            .NotEmpty().When(x => PipelineFlowTargets.ByName(x.TargetKind).NamesContainer)
            .WithMessage("An intended flow that names a container must give its name");
        RuleFor(x => x.ContainerName)
            .Null().When(x => !PipelineFlowTargets.ByName(x.TargetKind).NamesContainer && !ReferenceEquals(PipelineFlowTargets.ByName(x.TargetKind), PipelineFlowTargets.NotFound))
            .WithMessage("An intended flow of this kind does not name a container");
    }
}
