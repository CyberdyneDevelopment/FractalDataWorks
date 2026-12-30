@FDW-7989 @P0 @Security
Feature: The tenant a trigger records its execution item in
  A trigger records its execution item in the caller's own tenant, unless the host's trigger states the run's tenant through RunTenantOf, as an
  event trigger whose run belongs to another tenant than the workload that calls it must. Whatever it states, the tracker judges it: these
  scenarios check only what the trigger hands the tracker (FDW-7989).

  Scenario: A trigger that states no run tenant records the item in the caller's own tenant
    Given a trigger that states no run tenant
    When a caller of the tenant "0a000000-0000-0000-0000-00000000000a" fires it
    Then the tracker was asked to record one item, in the tenant "0a000000-0000-0000-0000-00000000000a"

  Scenario: An event trigger records the item in the tenant of the run it states
    Given an event trigger whose run belongs to the tenant "FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF"
    When a caller of no tenant fires it
    Then the tracker was asked to record one item, in the tenant "FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF"

  # The tracker's refusal is answered by its own code: the empty tenant is the caller's mistake, a 400, never the fixed 500 it was.
  Scenario: The tracker's refusal of the empty tenant is answered as the caller's mistake
    Given a trigger that states no run tenant
    And the tracker refuses the item with the code "OPERATIONS-21007" and the text "Execution item 'OnArrival' states the empty tenant"
    When a caller of the tenant "00000000-0000-0000-0000-000000000000" fires it
    Then the trigger answers with the HTTP status 400
