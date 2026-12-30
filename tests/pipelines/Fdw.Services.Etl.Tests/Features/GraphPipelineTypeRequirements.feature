@FDW-3865 @FDW-4488 @FDW-4588 @FDW-6244 @FDW-7323 @FDW-9495 @FDW-9496 @P0 @Etl
Feature: The graph pipeline type requires the services a run needs, each refused with its own coded message
  Each component's run and the pipeline's run are judged by their own evaluations, its waiting runs by the evaluations of the run queue, the status
  of a data set is read from the runs of the pipelines that write it, and, as every pipeline type does, a pipeline is read through the pipe.Pipeline configuration provider and described through the
  descriptions writer. A host that attached the option without one of them is refused at Initialize with that service's own code; a host that never
  attached it is not asked.

  Scenario: The graph type requires exactly these services, each with its own code
    When the requirements of the graph pipeline type are read
    Then they are exactly these, each with its code:
      | service                        | code                 |
      | IEvaluations<ComponentRun>     | RUNEVALUATION-23004  |
      | IEvaluations<PipelineRun>      | RUNEVALUATION-23007  |
      | IEvaluations<RunQueue>         | WAITEVALUATION-22170 |
      | IDataSetWriterRuns             | FLOW-60350           |
      | IPipelineConfigurationProvider | PIPELINES-60833      |
      | IDescriptionWriter             | PIPELINES-60860      |
