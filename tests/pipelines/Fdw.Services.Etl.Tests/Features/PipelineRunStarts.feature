@FDW-1381 @Etl @nonparallelizable
Feature: A run started from inside another run
  A run that a pipeline's step starts is the child of the run that started it, belongs to its tenant, acts with its roles, carries typed
  parameters, and has a run row that holds its start and end (FDW-1381). The run that starts it is a run of "Orders" in the tenant
  "22222222-0000-0000-0000-000000000002", and the tracker opens the run started as "33333333-0000-0000-0000-000000000003".

  Background:
    Given the run starter's host keeps its runs in the operational store "OpsDb"

  @P0
  Scenario: A triggered run is announced to the organization that owns its pipeline
    Given the pipeline "Consolidate" is owned by the organization "55555555-0000-0000-0000-000000000005" and declares no parameters
    When the run starts the pipeline "Consolidate"
    Then the starter accepts the start
    And the run started was announced once as "Triggered" by "Consolidate" to the organization "55555555-0000-0000-0000-000000000005"
    And one run was announced as "Triggered"

  @P1
  Scenario: A triggered run of a pipeline that states no organization is announced to none
    Given the pipeline "Consolidate" declares no parameters
    When the run starts the pipeline "Consolidate"
    Then the starter accepts the start
    And the run started was announced once as "Triggered" by "Consolidate" to no organization

  @P1
  Scenario: A started run records the parameters it was given on its own record
    Given the pipeline "Consolidate" declares the parameter "Region" of the type "String"
    When the run starts the pipeline "Consolidate" with "Region" set to "ERCOT"
    Then the starter accepts the start
    And one event was recorded, on the run started, of its parameters: "Region", given

  @P1
  Scenario: A parameter that took its declared default is recorded as not given
    Given the pipeline "Consolidate" declares the parameter "Region" of the type "String" with the default "ERCOT"
    When the run starts the pipeline "Consolidate"
    Then the starter accepts the start
    And one event was recorded, on the run started, of its parameters: "Region", not given

  @P1
  Scenario: A pipeline that declares no parameters records no event
    Given the pipeline "Consolidate" declares no parameters
    When the run starts the pipeline "Consolidate"
    Then the starter accepts the start
    And no event was recorded

  @P0
  Scenario: A started run is the child of the run that started it, in its tenant and with its roles
    Given the pipeline "Consolidate" declares the parameter "Region" of the type "String"
    When the run starts the pipeline "Consolidate" with "Region" set to "ERCOT"
    Then the start answers the run started
    And the tracker opened one job, "Consolidate_" and more, of the pipeline in the tenant, under the run that started it and in its correlation, from the source "Pipeline:Orders"
    And one request was queued, for the run started of the pipeline "Consolidate" in the tenant, with the roles "etl-runner", from the source "Pipeline:Orders", with "Region" set to "ERCOT"

  @P0 @DataIntegrity
  Scenario: The run row is written before the run is queued, so its start and end have a row to land on
    Given the pipeline "Consolidate" declares no parameters
    When the run starts the pipeline "Consolidate"
    Then one row was written
    And one request was queued

  @P0 @DataIntegrity
  Scenario: A run stated by its id is found by its id, and one stated by its name by its name
    Given the pipeline "Consolidate" declares no parameters
    When the run starts the pipeline by its id
    And the run starts the pipeline "Consolidate"
    Then the pipeline was read once by its id and once by the name "Consolidate"

  @P0 @DataIntegrity
  Scenario Outline: A start that states the pipeline by both its id and its name, or by neither, is refused
    Given the pipeline "Consolidate" declares no parameters
    When the run starts the pipeline stated by <stated>
    Then the start is refused, stating "<reason>"
    And no request was queued

    Examples:
      | stated                       | reason  |
      | both its id and its name     | both    |
      | neither its id nor its name  | neither |

  @P0 @DataIntegrity
  Scenario: A pipeline that requires approval is refused, because a start from inside a run has no person to wait for
    Given the pipeline "Consolidate" requires approval to run
    When the run starts the pipeline "Consolidate"
    Then the start is refused, stating "requires approval"
    And the starter opened no run
    And no request was queued

  @P0 @DataIntegrity
  Scenario: A pipeline that cannot be found is refused before anything is written
    Given no pipeline "Gone" is found
    When the run starts the pipeline "Gone"
    Then the start is refused, stating "Gone"
    And the starter opened no run
    And no row was written

  @P0 @DataIntegrity
  Scenario: A pipeline whose read fails is refused with the read's own code before anything is written
    Given the read of the pipeline "Gone" fails with the code "FDW-90021" and the text "the store refused the query"
    When the run starts the pipeline "Gone"
    Then the start is refused, its first failure with the code "FDW-90021" and the text "the store refused the query"
    And the starter opened no run
    And no row was written

  @P0 @DataIntegrity
  Scenario: A check of a pipeline that is not there refuses it, and a check whose read fails passes the read's own code up
    Given no pipeline "Gone" is found
    And the read of the pipeline "Broken" fails with the code "FDW-90021" and the text "the store refused the query"
    When the pipeline "Gone" is checked for the parameter names ""
    And the pipeline "Broken" is checked for the parameter names ""
    Then the check of "Gone" is refused, stating "Gone"
    And the check of "Broken" is refused, its first failure with the code "FDW-90021"

  @P0 @DataIntegrity
  Scenario: A pipeline that is the run it would be started under is refused, because it would never end
    Given the pipeline "Consolidate" declares no parameters
    And the run that starts it is itself a run of "Consolidate"
    When the run starts the pipeline "Consolidate"
    Then the start is refused, stating "never end"
    And no request was queued

  @P0 @DataIntegrity
  Scenario: A pipeline that started an ancestor further up the chain is refused too
    Given the pipeline "Consolidate" declares no parameters
    And the run that starts it is a run of "Orders" under a run of "Consolidate"
    When the run starts the pipeline "Consolidate"
    Then the start is refused, stating "never end"

  @P0 @DataIntegrity
  Scenario: A pipeline the provider answers with no value is refused, saying what that means
    Given no pipeline "Gone" is found
    When the run starts the pipeline "Gone"
    Then the start is refused, stating "no pipeline of that name is visible"

  @P0 @DataIntegrity
  Scenario: A parameter the pipeline does not declare is refused, stating it
    Given the pipeline "Consolidate" declares the parameter "Region" of the type "String"
    When the run starts the pipeline "Consolidate" with "Mood" set to "x"
    Then the start is refused, stating "Mood"
    And no request was queued

  @P0 @DataIntegrity
  Scenario: A required parameter left out is refused, stating it
    Given the pipeline "Consolidate" declares the required parameter "Region" of the type "String"
    When the run starts the pipeline "Consolidate"
    Then the start is refused, stating "Region"

  @P0 @DataIntegrity
  Scenario: A graph pipeline's parameters are typed and queued with the run
    Given the pipeline "Consolidate" declares the required parameter "Limit" of the type "Int32"
    When the run starts the pipeline "Consolidate" with "Limit" set to "42"
    Then the starter accepts the start
    And one request was queued, with "Limit" set to the number 42

  @P0 @DataIntegrity
  Scenario: A parameter a graph pipeline does not declare is refused, stating it
    Given the pipeline "Consolidate" declares the parameter "Limit" of the type "Int32"
    When the run starts the pipeline "Consolidate" with "Mood" set to "x"
    Then the start is refused, stating "Mood"
    And no request was queued

  @P0 @DataIntegrity
  Scenario: A check of the names a schedule supplies reads a graph pipeline's parameters
    Given the pipeline "Consolidate" declares the required parameter "Limit" of the type "Int32"
    When the pipeline "Consolidate" is checked for each list of parameter names
      | names |
      | Limit |
      | Mood  |
    Then the checks answer, in turn, "success, failure"

  @P0 @DataIntegrity
  Scenario: A start to be awaited on a host with no completion signaler is refused, not started unawaitable
    Given the pipeline "Consolidate" declares no parameters
    And the run starter's host has no completion signaler
    When the run starts the pipeline "Consolidate" and waits for it
    Then the start is refused, stating "signaler"
    And no request was queued

  @P0 @DataIntegrity
  Scenario: A host that states no operational store cannot start a run
    Given the pipeline "Consolidate" declares no parameters
    And the run starter's host states no operational store
    When the run starts the pipeline "Consolidate"
    Then the start is refused, stating "PipelineRuns row"
    And no request was queued

  @P0 @DataIntegrity
  Scenario: A full queue closes the run it opened as failed, and releases the completion
    Given the pipeline "Consolidate" declares no parameters
    And the queue is full: "The queue of pipeline triggers holds 1 and is full"
    When the run starts the pipeline "Consolidate" and waits for it
    Then the start is refused
    And the run started was completed once as failed with the code "QueueFull"
    And the completion of the run started was registered once and released once

  @P0 @DataIntegrity
  Scenario: A run an evaluation stops closes the run it opened as ServerBusy, stating the evaluation, and releases the completion
    Given the pipeline "Consolidate" declares no parameters
    And the queue stops runs: "The server is not taking new runs: the evaluation 'Queue full' fires"
    When the run starts the pipeline "Consolidate" and waits for it
    Then the start is refused, stating "Queue full"
    And the run started was completed once as failed with the code "ServerBusy", stating "Queue full"
    And the completion of the run started was released once

  @P0 @DataIntegrity
  Scenario: A run row that cannot be written closes the run and queues nothing
    Given the pipeline "Consolidate" declares no parameters
    And every write of the run starter fails with "store refused"
    When the run starts the pipeline "Consolidate"
    Then the start is refused
    And the run started was completed once as failed with the code "RunRowNotWritten", without "store refused"
    And no request was queued

  @P0
  Scenario: A check judges the names, without any value
    Given the pipeline "Consolidate" declares the required parameter "Region" of the type "String"
    When the pipeline "Consolidate" is checked for each list of parameter names
      | names          |
      | Region         |
      |                |
      | Region, Mood   |
      | Region, region |
    Then the checks answer, in turn, "success, failure, failure, failure"

  @P1
  Scenario: Awaiting a run waits on the completion signaler, and always releases it
    Given the completion signaler answers that the run started succeeded
    When the run started is awaited
    Then the wait answers that the run succeeded
    And the completion of the run started was released once

  @P0
  Scenario: A run that waits for the run it started hands its place back, and takes it again
    # Both runs are of one pipeline whose cap is one and the limits allow four, so only the hand-back lets the child in.
    Given a run of the pipeline "Consolidate", capped at one run at a time, has taken its place
    And the run started takes and leaves the same place while the completion signaler is waited on
    When the run that took its place holds it and awaits the run started
    Then the run started ran while the run that started it waited
    And the place is held again once the wait ends

  @P0 @DataIntegrity
  Scenario: A chain that would be longer than the setting allows is refused, stating the length and the most
    Given the pipeline "Consolidate" declares no parameters
    And the most runs a chain may hold is 2
    And the run that starts it is a run of "Orders" under a run of "Intake"
    When the run starts the pipeline "Consolidate"
    Then the start is refused, stating "run number 3"
    And the start is refused, stating "at most 2"
    And no request was queued

  @P0 @DataIntegrity
  Scenario: A chain exactly as long as the setting allows is started
    Given the pipeline "Consolidate" declares no parameters
    And the most runs a chain may hold is 2
    When the run starts the pipeline "Consolidate"
    Then the starter accepts the start
    And one request was queued

  @P0 @DataIntegrity
  Scenario: A start under another run when the chain setting is not set is refused, stating the setting
    Given the pipeline "Consolidate" declares no parameters
    And the most runs a chain may hold is 0
    When the run starts the pipeline "Consolidate"
    Then the start is refused, stating "MaxPipelineChainDepth"
    And no request was queued

  @P0 @DataIntegrity
  Scenario: An item above the start that is not a pipeline run is not counted in the chain
    Given the pipeline "Consolidate" declares no parameters
    And the most runs a chain may hold is 2
    And the run that starts it is a run of "Orders" under an item that is not a pipeline run
    When the run starts the pipeline "Consolidate"
    Then the starter accepts the start

  @P0 @Security
  Scenario: A start the author stated is not judged against offers
    Given the pipeline "Consolidate" declares no parameters
    And the run starter's host reads offers that must never be asked
    When the run starts the pipeline "Consolidate"
    Then the starter accepts the start

  @P0 @Security
  Scenario: A start stated by a variable on a host that reads no offers is refused
    Given the pipeline "Consolidate" declares no parameters
    When the run starts the pipeline "Consolidate", stated by a variable, for a person
    Then the start is refused, stating "reads no offers"
    And no request was queued

  @P0 @Security
  Scenario: A start stated by a variable for a pipeline not offered is refused, and one offered is started
    Given the pipeline "Consolidate" declares no parameters
    And the run starter's host reads offers that do not offer the pipeline
    When the run starts the pipeline "Consolidate", stated by a variable, for a person
    Then the start is refused, stating "is not offered"
    And no request was queued
    When the offers come to offer the pipeline
    And the run starts the pipeline "Consolidate", stated by a variable, for a person
    Then the starter accepts the start
    And one request was queued

  @P0 @Security
  Scenario: An offer that cannot be read refuses the start, and nothing is assumed offered
    Given the pipeline "Consolidate" declares no parameters
    And the run starter's host reads offers that cannot be read: "the store is down"
    When the run starts the pipeline "Consolidate", stated by a variable, for a person
    Then the start is refused, stating "could not be read"
    And the codes of the refused start are "PIPELINERUN-70827" and then "STORE-71000"
    And no request was queued
