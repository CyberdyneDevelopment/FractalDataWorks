@FDW-9167
Feature: A person who holds pipelines:execute starts a workflow through its route
  POST /workflows/{Name}/execute starts a workflow run. Its policy was derived from the route's resource name, workflows:execute, and no seed supplies that permission, so the
  route refused every caller in 1.8.0 (FDW-9167, the class of fault FDW-9165 showed). It asks pipelines:execute, as every other route that starts a run does. The unit test reads the
  policy string; this scenario sends the request and reads what it made.

  The route is on the ETL host (FDW_SCENARIO_ETL_HOST), which the API host does not forward. The person is the one of FDW_SCENARIO_TOKEN, who holds pipelines:execute (README).
  The route looks up no workflow by name: it records an execution item for the name it is given and answers 201 with its id, so the scenario starts a workflow of its own made-up name and
  reads the record back. The record stays (an execution is history); its name says it was a scenario's.

  Scenario: A person who may start runs starts a workflow and reads its record
    Given a person who may start runs
    When the person starts a workflow of a made-up name through its route
    Then the workflow route answers status 201 with the code "OPS-11005"
    And the run it recorded reads back with a state
