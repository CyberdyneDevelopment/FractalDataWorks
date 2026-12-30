@FDW-4611 @FDW-9493 @FDW-9495 @Etl @nonparallelizable
Feature: The admission gate and the wait reporter work in a scope of their own, under the tenant of the run or the subject
  The evaluations of the run queue are scoped, and they hand their scope's services to the policies, so a singleton that held them would
  keep one set for every tenant for the life of the process, and a hold check made in the flow of the trigger's caller would read the caller's tenant's
  evaluations, not the run's.

  @P0
  Scenario: Each check reads the evaluations of the tenant of its run, whatever tenant the caller acts in
    Given the caller acts in its own tenant
    When the gate checks a run of tenant A and then a run of tenant B
    Then the rules that hold were asked under tenants A then B
    And the caller still acts in its own tenant

  @P0
  Scenario: Each check resolves its own evaluations
    When the gate checks a run of tenant A and then a run of tenant B
    Then 2 scoped objects were asked

  @P0
  Scenario: Each subject is reported to the evaluations of its own tenant's scope
    Given the caller acts in its own tenant
    When the wait reporter reports runs waiting for tenants A and B
    Then the waits were reported under tenants A and B, 4 reports in all
    And 4 scoped objects were asked
    And the caller still acts in its own tenant

  @P0
  Scenario: The monitor resolves in a container that refuses a singleton that holds a scoped service
    When the pipeline execution queue is registered in a container that validates scopes
    Then the wait monitor, the admission gate and the wait reporter all resolve
