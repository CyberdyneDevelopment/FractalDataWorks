@FDW-8428 @P0 @Security
Feature: Which tenant a person's manual trigger records
  A person's manual trigger of a pipeline records its run in the tenant a server setting chooses (ManualTriggerRecordsTenantOf): the person's own,
  shipped, or the pipeline's. The choice changes only which tenant the trigger states; the tracker still records an item only in a tenant the caller
  may change, so no choice gives a caller more reach. When no tenant can be settled the refusal says why in the caller's own words (FDW-8428).

  Scenario Outline: The setting says which choice applies
    Given the server setting "ManualTriggerRecordsTenantOf" states "<value>"
    When the current choice of the trigger's tenant is asked
    Then the choice is "<choice>"

    Examples:
      | value    | choice   |
      | Caller   | Caller   |
      | Pipeline | Pipeline |

  Scenario: With no row, the value the host declares applies, shipped as the caller's
    When the current choice of the trigger's tenant is asked
    Then the choice is "Caller"

  Scenario: With no row, a host that declares the pipeline's tenant gets it
    Given the host declares "ManualTriggerRecordsTenantOf" as "Pipeline"
    When the current choice of the trigger's tenant is asked
    Then the choice is "Pipeline"

  Scenario: A row wins over the value the host declares
    Given the host declares "ManualTriggerRecordsTenantOf" as "Pipeline"
    And the server setting "ManualTriggerRecordsTenantOf" states "Caller"
    When the current choice of the trigger's tenant is asked
    Then the choice is "Caller"

  Scenario: A row that is not active states nothing
    Given the server setting "ManualTriggerRecordsTenantOf" states "Pipeline" in a row that is not active
    When the current choice of the trigger's tenant is asked
    Then the choice is "Caller"

  Scenario: A change of the setting takes effect without a restart
    Given the server setting "ManualTriggerRecordsTenantOf" states "Caller"
    When the current choice of the trigger's tenant is asked
    Then the choice is "Caller"
    When the server setting "ManualTriggerRecordsTenantOf" states "Pipeline"
    And the current choice of the trigger's tenant is asked
    Then the choice is "Pipeline"

  Scenario Outline: A value that is neither choice is refused naming the setting and the choices, never read as the shipped value
    Given the server setting "ManualTriggerRecordsTenantOf" states "<value>"
    When the current choice of the trigger's tenant is asked
    Then the choice is refused with the code "OPERATIONS-61005"
    And the refusal names the choices "Caller, Pipeline"

    Examples:
      | value        |
      | Both         |
      | caller       |
      | pipeline     |

  Scenario: A setting that cannot be read is a failure, never the shipped value
    Given every read of the server settings fails
    When the current choice of the trigger's tenant is asked
    Then the answer is the setting read's failure

  Scenario Outline: Each choice gives the tenant it names
    Given the server setting "ManualTriggerRecordsTenantOf" states "<value>"
    When the trigger's tenant is worked out for a caller in "<caller tenant>" and a pipeline of "<pipeline tenant>"
    Then the trigger states the tenant "<stated>"
    And the choice needs the pipeline's tenant <needs>

    Examples:
      | value    | caller tenant | pipeline tenant | stated   | needs |
      | Caller   | tenant B      | global          | tenant B | false |
      | Caller   | global        | tenant B        | global   | false |
      | Pipeline | tenant B      | global          | global   | true  |
      | Pipeline | global        | tenant B        | tenant B | true  |
      | Pipeline | tenant B      | tenant B        | tenant B | true  |
      | Pipeline | tenant B      | system          | system   | true  |

  Scenario: The pipeline's choice states no tenant when it was given none, never the caller's
    Given the server setting "ManualTriggerRecordsTenantOf" states "Pipeline"
    When the trigger's tenant is worked out for a caller in "tenant B" and a pipeline of no tenant
    Then the trigger states no tenant

  Scenario: Under the pipeline's choice a person acting in the global tenant records the run in the pipeline's tenant
    Given the caller is "a person with the global claim"
    When the caller records a root item for the tenant "tenant B"
    Then the root item is recorded in the tenant "tenant B"

  Scenario Outline: Under the pipeline's choice nobody else records a run in another tenant's name
    Given the caller is "<caller>"
    When the caller records a root item for the tenant "<tenant>"
    Then the record is refused with the code "OPERATIONS-21006"
    And the refusal is answered with the HTTP status 400
    And nothing is recorded

    Examples:
      | caller                                   | tenant   |
      | a token of tenant B of a global member   | global   |
      | a run of tenant B                        | global   |
      | a global tenant token of a member        | tenant B |

  Scenario Outline: Each refusal of a run's tenant tells the caller what is wrong and what to state
    Given the caller is "<caller>"
    When the caller records <record>
    Then the record is refused with the code "<code>"
    And the refusal tells the caller "<text>"

    Examples:
      | caller                       | record                              | code             | text                                                                                                   |
      | the system                   | a root item stating no tenant       | OPERATIONS-21004 | The run has no tenant: your sign-in states none and the request states none. State the tenant the run belongs to, or sign in to a tenant. |
      | the system                   | a root item for the tenant "empty"  | OPERATIONS-21007 | The run's tenant is the empty tenant (00000000-0000-0000-0000-000000000000), which is no tenant. State a real tenant for the run, or sign in to a tenant. |
      | a run of tenant B            | a root item for the tenant "global" | OPERATIONS-21006 | The run's tenant is not one you act in. State a tenant you act in, or sign in to that tenant.         |
