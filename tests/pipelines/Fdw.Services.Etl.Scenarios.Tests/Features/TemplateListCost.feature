@FDW-8840 @measure
Feature: What one call of the pipeline templates list costs, and that a template saved last is listed
  The templates list reads every pipeline in batches and then the own record of each pipeline (FDW-8810), so its cost grows with the number of pipelines the host holds, not with
  the number of templates. This feature measures one call on a host that holds about 190 pipelines, through the ETL host and through the API host that forwards to it (FDW-8831), and
  shows on a host that holds more than 200 that a template saved last is listed through both routes. The cost is written to the run's output, one line for each route:
  "FDW-8840 route=... pipelines=... templates=... first=...ms min=...ms median=...ms max=...ms". Nothing is asserted about the time: the number is what the item asks for.

  The scenarios add pipelines (scn-cost-...) until the host holds the size stated, and remove what they added. They need FDW_SCENARIO_COST_MAX_ADDED, the most pipelines a run may
  add, and stop, saying so, when the size asked for needs more.

  Background:
    Given a person who may write pipelines

  Scenario Outline: One call of the templates list on a host that holds <pipelines> pipelines
    Given the host holds at least <pipelines> pipelines
    And a template saved last
    When the person lists the templates 6 times through the "ETL" host
    And the person lists the templates 6 times through the "API" host
    Then the template saved last is listed through the "ETL" host
    And the template saved last is listed through the "API" host

    Examples:
      | pipelines |
      | 190       |
      | 210       |
