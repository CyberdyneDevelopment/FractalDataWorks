@FDW-11040
Feature: A save never puts another person's rights behind new content
  A schedule runs a pipeline with the rights of the person who set it up. Somebody who may edit the pipeline, and does not hold those rights, cannot change what it runs.
  Before FDW-11040 every one of the saves refused here was accepted, and the next fire ran the new content with the first person's rights.
  The first person is the one of FDW_SCENARIO_TOKEN; the manager and the writer are two other people of the same tenant (README). The schedules are disabled: a disabled
  schedule still holds its rights, and no scenario starts a run.

  Scenario: A schedule that holds a grant of another person refuses the change
    Given a pipeline the first person made
    And a disabled schedule of the first person with a grant on that pipeline
    When the manager changes what the pipeline reads
    Then the save is answered 403 with the code "RUNRIGHTS-100020"
    When the first person changes what the pipeline reads
    Then the save is answered 200

  Scenario: A schedule that holds run roles the caller does not hold refuses the change
    Given a pipeline the first person made
    And a disabled schedule of the first person with run roles on that pipeline
    When the manager changes what the pipeline reads
    Then the save is answered 403 with the code "RUNRIGHTS-100020"

  Scenario: A save that does not change what a run does is not refused
    Given a pipeline the first person made
    And a disabled schedule of the first person with run roles on that pipeline
    When the manager saves the pipeline as it is
    Then the save is answered 200

  Scenario: A manager removes the rights that block a save
    Given a pipeline the first person made
    And a disabled schedule of the first person with run roles on that pipeline
    When the manager removes the rights of that schedule
    Then the save is answered 204
    When the manager changes what the pipeline reads
    Then the save is answered 200

  Scenario: A person who manages no owning workspace removes nothing
    Given a pipeline the first person made
    And a disabled schedule of the first person with run roles on that pipeline
    When the writer removes the rights of that schedule
    Then the save is answered 403 with the code "RUNRIGHTS-100021"

  Scenario: A person who manages no owning workspace cannot change the pipeline
    Given a pipeline the first person made
    When the writer changes what the pipeline reads
    Then the save is answered 403 with the code "PIPELINEACCESS-100001"

  Scenario: A workspace that owns a pipeline is not deleted
    Given a pipeline the first person made
    And a workspace of the first person that owns that pipeline
    When the first person deletes that workspace
    Then the save is answered 400 with the code "PIPELINEACCESS-20951"
