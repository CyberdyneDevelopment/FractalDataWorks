@FDW-6141 @Etl @nonparallelizable
Feature: A run of a pipeline at once
  A request starts the stored graph at once, in the host that took it, under the limits its pipeline states and the ceilings in force. The run is
  opened as every run is, its row states the AtOnce run mode and the host and slot that ran it, run control holds it so a stop reaches it, and the
  shared run code runs it without the queue or the scheduler (FDW-6141). A pipeline an AtOnce run starts is carried out at once under what is left
  of its parent's time and steps (FDW-6701).

  Background:
    Given the at-once runner's host keeps its runs in the operational store "OpsDb"
    And the interactive ceilings in force are 600 seconds and 200 steps
    And the at-once pipeline "Chat" states a time limit of 120 seconds and a step limit of 40 steps

  @FDW-7033 @P0 @Configuration
  Scenario: A start on a host that states no operational store is refused with its code, and nothing is opened or run
    Given the at-once runner's host states no operational store
    When the at-once runner starts the pipeline
    Then the at-once start is refused with the code "PIPELINERUN-60805"
    And the at-once runner opened nothing and ran nothing

  @FDW-9891 @P0 @Configuration
  Scenario: A start on a host that carries out no runs is refused with its code, and nothing is opened or run
    Given the at-once runner's host carries out no runs
    When the at-once runner starts the pipeline
    Then the at-once start is refused with the code "PIPELINERUN-60806"
    And the at-once runner opened nothing and ran nothing

  @P0 @Configuration
  Scenario: The runner carries out the AtOnce run mode
    Then the at-once runner's run mode is "AtOnce"

  @P0 @DataIntegrity
  Scenario: A start answers the execution at once, and the shared run code runs it without the queue
    When the at-once runner starts the pipeline
    Then the at-once start answers the execution it opened
    And the run code is running the at-once run, which has not ended
    And the run code was given the opened execution of the pipeline "Chat" in its tenant, for its person, from the source "Api", with no refusal

  @P0 @DataIntegrity
  Scenario: The run row states the AtOnce run mode, the person, and the host and slot that ran it
    When the at-once runner starts the pipeline
    Then the at-once start succeeds
    And the at-once runner wrote one run row, for the opened execution, in the run mode "AtOnce", for its person, on the host "Reference.Api" and the slot "b"

  @P0 @DataIntegrity
  Scenario: The run's time limit is the one its pipeline states
    When the at-once runner starts the pipeline
    Then the run code was given a time limit of 120 seconds

  @P0 @DataIntegrity
  Scenario: The run's step limit is the one its pipeline states, and travels with the request
    When the at-once runner starts the pipeline
    Then the run code was given a step limit of 40 steps

  @P0 @DataIntegrity
  Scenario Outline: A caller can only shorten the time limit its pipeline states
    When the at-once runner starts the pipeline with a time limit of <caller> seconds from its caller
    Then the run code was given a time limit of <limit> seconds

    Examples:
      | caller | limit |
      | 30     | 30    |
      | 900    | 120   |

  @P0 @Security
  Scenario: Run control holds a run while it runs, so a stop reaches it
    When the at-once runner starts the pipeline
    And run control stops the at-once run
    Then the stop is taken, and the at-once run and its token are cancelled

  @P0 @Security
  Scenario: Once the run has ended, run control holds nothing of it
    When the at-once runner starts the pipeline
    And the at-once run ends
    Then a stop of the at-once run is refused

  @P0 @DataIntegrity
  Scenario: An execution the caller opened is run without a second record
    When the at-once runner starts the pipeline, which its caller opened with the parameter "Region" set to "ERCOT"
    Then the at-once start answers the execution its caller opened
    And the at-once runner opened no execution
    And the at-once runner wrote nothing
    And the run code was given the opened execution with the parameter "Region" set to "ERCOT"

  @P0 @Configuration
  Scenario: A pipeline that states no time limit is refused, and nothing is opened
    Given the at-once pipeline states no time limit
    When the at-once runner starts the pipeline
    Then the at-once start is refused with the code "PIPELINERUN-20845"
    And the at-once runner opened nothing and ran nothing

  @P0 @Configuration
  Scenario: A pipeline that states no step limit is refused, and nothing is opened
    Given the at-once pipeline states no step limit
    When the at-once runner starts the pipeline
    Then the at-once start is refused with the code "PIPELINERUN-20845"
    And the at-once runner opened nothing and ran nothing

  @P0 @Configuration
  Scenario: A time limit above the ceiling in force refuses the run, and nothing is opened or lowered
    Given the interactive ceilings in force are 60 seconds and 200 steps
    When the at-once runner starts the pipeline
    Then the at-once start is refused with the code "PIPELINERUN-20841"
    And the at-once runner opened nothing and ran nothing

  @P0 @Configuration
  Scenario: A step limit above the ceiling in force refuses the run, and nothing is opened or lowered
    Given the interactive ceilings in force are 600 seconds and 10 steps
    When the at-once runner starts the pipeline
    Then the at-once start is refused with the code "PIPELINERUN-20841"
    And the at-once runner opened nothing and ran nothing

  @P0 @Configuration
  Scenario Outline: A ceiling that is not set refuses the run, stating the setting, and nothing is opened
    Given the ceiling setting "<setting>" is not set
    When the at-once runner starts the pipeline
    Then the at-once start is refused with the code "PIPELINERUN-20844"
    And the at-once refusal states "<setting>"
    And the at-once runner opened nothing and ran nothing

    Examples:
      | setting                         |
      | InteractiveMaxRunSecondsCeiling |
      | InteractiveMaxStepsCeiling      |

  @FDW-6701 @P0 @DataIntegrity
  Scenario: A child with no limits of its own is bounded by its parent's, and its steps count against them
    Given the at-once pipeline is a child that states no limits of its own
    And the at-once run is started under a parent run with 100 seconds and 3 steps left
    When the at-once runner starts the pipeline
    Then the at-once start succeeds
    And the run code's limits end when the parent's do
    And the run code's limits take 3 steps
    And the parent run has 0 steps left
    And the run code's limits take no further step

  @FDW-6701 @P0 @DataIntegrity
  Scenario: A child's own shorter limits narrow its parent's, and never extend them
    Given the at-once pipeline is a child that states a time limit of 10 seconds and a step limit of 2 steps
    And the at-once run is started under a parent run with 100 seconds and 50 steps left
    When the at-once runner starts the pipeline
    Then the at-once start succeeds
    And the run code's limits end before the parent's do
    And the run code's limits have 2 steps left

  @FDW-6701 @P0 @DataIntegrity
  Scenario: The row of a child of an AtOnce run states AtOnce, whatever its pipeline type says
    Given the at-once pipeline is a child that states no limits of its own
    And the at-once run is started under a parent run with 100 seconds and 3 steps left
    When the at-once runner starts the pipeline
    Then the at-once start succeeds
    And the at-once runner wrote one run row, in the run mode "AtOnce"

  @FDW-6701 @P0 @Configuration
  Scenario: A pipeline that states no limits and has no parent is still refused, stating the limit
    Given the at-once pipeline is a child that states no limits of its own
    When the at-once runner starts the pipeline
    Then the at-once start is refused with the code "PIPELINERUN-20845"
    And the at-once runner opened nothing and ran nothing
