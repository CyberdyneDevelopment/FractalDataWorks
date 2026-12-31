@FDW-11040 @FDW-11076
Feature: A run runs only what it was started with
  A run that carries rights is started with the content of the pipeline as it was then. A change made while the run waits, before a pipeline it starts is reached,
  or before its question is answered, ends in a refusal. Before FDW-11040 the changed content ran with the rights of the person who started the run.

  Scenario: A run held for approval is refused after a change
    Given a pipeline whose runs wait for approval
    When a run of the pipeline is started
    And the run waits for approval
    And what the pipeline reads is changed
    And the run is approved
    Then the waiting run fails with "PIPELINECONTENT-60872"

  Scenario: A queued run is refused after a change
    Given a slow pipeline that queues a second run
    When a second run of the pipeline is started while the first one runs
    And what the queueing pipeline reads is changed
    Then the waiting run fails with "PIPELINECONTENT-60872"

  Scenario: A pipeline started in the middle of a run is refused after a change
    Given a slow pipeline that then starts a second pipeline
    When a run of the pipeline is started
    And the run is running
    And what the second pipeline reads is changed
    Then the run of the second pipeline fails with "PIPELINECONTENT-60872"

  Scenario: A kept question is refused when the pipeline its answer starts has changed
    Given a pipeline that asks a question whose answer starts a second pipeline
    When a run of the pipeline is started
    And the run has completed
    And what the second pipeline of the question reads is changed
    And the question is answered
    Then the answer is refused with "PIPELINECONTENT-60874"
