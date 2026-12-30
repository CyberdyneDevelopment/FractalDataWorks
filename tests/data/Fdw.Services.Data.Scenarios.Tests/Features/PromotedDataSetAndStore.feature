@FDW-8982 @FDW-9165
Feature: A promoted data set and a promoted data store move to the target workspace
  A promotion moves what a workspace owns into another workspace in one unit, through the movers of the data set and data store kinds (FDW-8982). The framework tests
  prove each mover against fakes of its provider; these scenarios prove them on a started host with real calls, which is what the fakes cannot say.

  What the scenarios assert is what the host answers; none of it is settled by reading source (FDW-9165). The questions a red here answers:
  - Does a data set made with the owner {Workspace, source} come to hold that stored pair, so the mover does not refuse PromotionOwnerNotReconciled?
  - Does POST /workspaces make a workspace from the Data template whose body states holdsDevelopmentWork true and acceptsPromotions false (the source), and one that states
    the reverse (the target), Status Active, Visibility Private, JoinPolicy Closed?
  - Does attaching a data store with the relationship Owns write the one Owns row the promotion claims of the source?
  - Does the person who holds datasets:write pass the mover's update check, which asks the permission the data set update route asks (FDW-8982)?

  Background:
    Given a person who may promote items
    And a Data development workspace as the source and a Data workspace as the target

  Scenario: A data set the source workspace owns is promoted and is read through the target
    Given a data set owned by the source workspace over the orders container
    And the rows of the data set to be promoted are read
    When the person promotes the data set from the source into the target
    Then the answer status is 200
    And reading the promoted data set answers the rows it answered before
    And the data set is listed as arrived in the target and as left from the source

  Scenario: A data store the source workspace owns is promoted and is still read by its name
    Given a data store the source workspace owns
    When the person promotes the data store from the source into the target
    Then the answer status is 200
    And the data store is still read by its name
    And the data store is listed as arrived in the target and as left from the source
