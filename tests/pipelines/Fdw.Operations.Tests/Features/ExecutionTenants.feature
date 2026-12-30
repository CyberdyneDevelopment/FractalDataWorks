@FDW-1073 @P0 @Security
Feature: Which tenant an execution item belongs to, and who reaches it
  Every execution item belongs to one tenant, and every read and control reaches only the items of the tenant the caller acts in (FDW-1073).
  A read that fails is passed up as it failed: only a read that finds nothing answers that the item is missing (FDW-8038).

  @FDW-8038
  Scenario: An item the read does not find is missing
    Given the store holds no execution items
    When a caller acting in tenant A reads an item that is not there
    Then the answer is a failure that says the item is missing, with the single code "OPERATIONS-31000"

  @FDW-8038
  Scenario: A read that fails passes its failure up and does not answer that the item is missing
    Given the store's item read fails with "the database is away"
    When a caller acting in tenant A reads an item that is not there
    Then the answer is a failure that does not say the item is missing, with the single message "the database is away"

  @FDW-8038
  Scenario: A cancelled read stays the gateway's cancel and does not answer that the item is missing
    Given the store's item read is cancelled
    When a caller acting in tenant A reads an item that is not there
    Then the answer carries the gateway's cancel code alone

  Scenario: A root item that states no tenant is refused and not written
    Given the store holds no execution items
    When a caller acting in no tenant creates a root item that states no tenant
    Then the answer is a failure
    And no item was written

  Scenario: A root item is written with the tenant it states
    Given the store holds no execution items
    When a caller acting in tenant A creates a root item for tenant A
    Then the answer is a success
    And the item written belongs to tenant A

  Scenario: A caller acting in one tenant cannot create an item for another
    Given the store holds no execution items
    When a caller acting in tenant A creates a root item for tenant B
    Then the answer is a failure
    And no item was written

  Scenario: A child item takes its parent's tenant
    Given the store holds a running item of tenant B
    When the system creates a child of that item that states no tenant
    Then the answer is a success
    And the item written belongs to tenant B

  Scenario: A child that states another tenant than its parent's is refused
    Given the store holds a running item of tenant B
    When the system creates a child of that item for tenant A
    Then the answer is a failure
    And no item was written

  Scenario: Another tenant's item reads as not found
    Given the store holds a running item of tenant B
    When a caller acting in tenant A reads that item
    Then the answer is a failure

  Scenario: A caller acting in the global tenant reads another tenant's item
    Given the store holds a running item of tenant B
    When a caller acting in the global tenant reads that item
    Then the answer is a success

  Scenario: Another tenant's run cannot be cancelled
    Given the store holds a running item of tenant B
    When a caller acting in tenant A moves that item to "Cancelled"
    Then the answer is a failure
    And nothing was written

  Scenario: A list carries the caller's tenant
    Given the store holds no execution items
    When a caller acting in tenant A lists executions
    Then the list's filter holds "TenantId" equal to tenant A

  Scenario: A list narrowed to a root run filters on the root execution item
    Given the store holds no execution items
    When a caller acting in tenant A lists the executions of one root run
    Then the list's filter holds "RootExecutionItemId" equal to that run
    And the list's filter holds "TenantId" equal to tenant A

  Scenario: A list with no root run has no root term
    Given the store holds no execution items
    When a caller acting in tenant A lists executions
    Then the list's filter holds no "RootExecutionItemId" term

  Scenario: A caller with no tenant lists nothing and queries nothing
    Given the store holds a running item of tenant A
    When a caller acting in no tenant lists executions
    Then the answer is a success with no items
    And the store was not queried for items

  Scenario: The system lists without a tenant term
    Given the store holds no execution items
    When the system lists executions
    Then the list's filter holds no "TenantId" term

  Scenario: The events of another tenant's item are empty
    Given the store holds a running item of tenant B
    When a caller acting in tenant A reads the events of that item
    Then the answer is a success with no events
