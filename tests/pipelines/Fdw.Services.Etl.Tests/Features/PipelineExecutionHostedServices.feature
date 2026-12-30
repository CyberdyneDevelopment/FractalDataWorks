@FDW-3975 @FDW-9502 @FDW-9704 @P0 @Etl
Feature: Which hosts host the services that run pipelines
  The queue consumer with its run recovery, the components publisher, the wait monitor's loop, the escalation timer, the holder of the runs that start at once, the start service
  of the stored runs (FDW-10331), the ExecutionMonitor run sweep and the removal of ended run grants are registered only by a host whose PipelineRuns row names its operational store and says it carries out runs, and the queued ones only
  when the row says the host takes up queued runs. A host with no row (the scheduler) registers only the two hosted services every host has: the holder of the claim settings (FDW-9102) and the stop
  grace (FDW-9091). What the row states is what the Host domain read and registered as the host's pipeline runs before the pipeline domains register.

  Scenario: A host with no PipelineRuns row registers only the holder of the claim settings and the stop grace
    Given a host with no PipelineRuns row
    When the host registers its pipeline execution
    Then it registers 2 hosted services
    And it registers the stop grace
    And it registers the wait evaluation monitor

  Scenario: A host whose row names its operational store but says it carries out no runs registers only the holder of the claim settings and the stop grace
    Given a host whose PipelineRuns row names the operational store "OpsDb" and says it carries out no runs
    When the host registers its pipeline execution
    Then it registers 2 hosted services
    And it registers the stop grace

  Scenario: A host whose row names its operational store registers eleven hosted services and the holder of the claim settings starts first
    Given a host whose PipelineRuns row names the operational store "OpsDb"
    When the host registers its pipeline execution
    Then it registers 11 hosted services
    And the first hosted service is the holder of the claim settings
    And the ExecutionMonitor run sweep is one of the hosted services
    And the removal of ended run grants is one of the hosted services

  Scenario: A host whose row names its operational store and says it takes up no queued runs registers only what at-once runs need
    Given a host whose PipelineRuns row names the operational store "OpsDb" and says it takes up no queued runs
    When the host registers its pipeline execution
    Then it registers 5 hosted services
    And the first hosted service is the holder of the claim settings
    And the holder of the runs that start at once and the recovery of at-once runs are among the hosted services
    And the queue consumer, the components publisher, the wait monitor's loop, the escalation timer and the ExecutionMonitor run sweep are not

  Scenario: A host that runs pipelines carries out the at-once run mode beside the queued one
    Given a host whose PipelineRuns row names the operational store "OpsDb"
    When the host registers its pipeline execution
    Then it registers the queued runner and the at-once runner

  Scenario: A host whose pipeline runs were not read registers no pipeline execution
    Given a host whose pipeline runs were not read
    When the host registers its pipeline execution
    Then the registration fails with the code of a host whose pipeline runs were not registered
    And it registers 0 hosted services
