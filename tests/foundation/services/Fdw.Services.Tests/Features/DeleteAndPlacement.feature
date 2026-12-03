@FDW-8470
Feature: A delete takes a member's workspace links with it where the host keeps them, and goes ahead where it keeps none
  A delete of a placed kind (data set, data store, pipeline, calculation) asks the host's placement to take the member's links away, in the unit that
  deletes it, before the member's rows go (FDW-8470). A host that registers no placement places nothing, so it keeps no link and its deletes go ahead as
  they did before; a data set variation, which is never placed when it is made, is deleted on either host (DR-12806).

  Scenario: A variation is deleted on a host that registers no placement
    Given a stored member that needs no placement, on a host that registers no placement
    When the member is deleted
    Then the delete succeeds and its unit commits

  Scenario: A placed member is deleted on a host that registers no placement
    Given a stored member that needs placement, on a host that registers no placement
    When the member is deleted
    Then the delete succeeds and its unit commits

  Scenario: A variation is unplaced, then deleted, on a host that registers a placement
    Given a stored member that needs no placement, on a host that registers a placement
    When the member is deleted
    Then the placement was asked once to take the member's links away, before any of its rows was retired
    And the delete succeeds and its unit commits
