@FDW-8470 @FDW-8740
Feature: A delete takes a member's workspace links with it where the host keeps them, and goes ahead where it keeps none
  A delete of a placed kind (data set, data store, pipeline, calculation) asks the host's placement to take the member's links away, in the unit that
  deletes it, after the member's own rows are retired (FDW-8470): a save places a member after its rows too, so a delete and a save take the tables in
  one order (scn5, FDW-9475). A host that registers no placement places nothing, so it keeps no link and its deletes go ahead as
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
    Then the placement was asked once to take the member's links away, after its rows were retired
    And the delete succeeds and its unit commits

  Scenario: A member whose provider states more than one link kind is unplaced from each of them (FDW-8740)
    Given a stored member whose provider states the link kinds "DataSet" and "DataView", on a host that registers a placement
    When the member is deleted
    Then the placement was asked to take the member's links away once for each of "DataSet" and "DataView", after its rows were retired
    And the delete succeeds and its unit commits

  Scenario: A member whose provider states no link kind is unplaced from the kind it places (FDW-8740)
    Given a stored member that needs placement, on a host that registers a placement
    When the member is deleted
    Then the placement was asked to take the member's links away once for each of "TestKind", after its rows were retired
    And the delete succeeds and its unit commits

  Scenario: A refusal to take the links of one kind away stops the delete (FDW-8740)
    Given a stored member whose provider states the link kinds "DataSet" and "DataView", on a host whose placement refuses the kind "DataSet"
    When the member is deleted
    Then the delete fails and its unit rolls back
