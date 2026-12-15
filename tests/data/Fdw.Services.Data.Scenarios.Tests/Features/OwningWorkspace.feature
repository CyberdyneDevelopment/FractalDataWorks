@FDW-9475
Feature: A thing made with an owning workspace is owned by it, and the workspace routes answer it
  A create request of an ownable kind may state the workspace that owns the new thing (owningWorkspace, FDW-9475). The Owns row is written there in the unit that makes it,
  the default placement does not run, and a stated workspace the caller may not add to refuses the create; it never falls back to the default workspace. The two read routes
  answer it: GET /workspaces/{Name}/resources lists what a workspace holds, and GET /workspaces/resources/{ResourceType}/{ResourceId}/owners lists who owns a thing.

  The source workspace is a DataDevelopmentWorkspace, so these scenarios also prove that the placement reads a workspace's row in the table of its own type. A calculation
  and a data view are made the same way: the calculation through the reference host's create, the data view through the data set provider, which owns it as a DataView.

  Background:
    Given a person who may promote items
    And a Data development workspace as the source and a Data workspace as the target

  Scenario: The stated workspace owns the data store, and both routes answer it
    Given a data store made with the source workspace as its owning workspace
    Then the resources of the source workspace list the data store as Owns
    And the resources of the source workspace narrowed to Uses do not list the data store
    And the owners of the data store are the source workspace only

  Scenario: A person who may not add to the stated workspace is refused, and nothing is made
    When the writer makes a data store stating the source workspace as its owning workspace
    Then the create is refused as one the writer may not make there
    And no data store of that name is read

  Scenario: A relationship filter the workspace routes do not know is refused
    When the person lists the resources of the source workspace narrowed to Holds
    Then the answer status is 400

  Scenario: A calculation made with a stated workspace is owned by it
    Given a calculation made with the source workspace as its owning workspace
    Then the owners of the calculation are the source workspace only

  Scenario: A data view made with a stated workspace is owned by it
    Given a data view made with the source workspace as its owning workspace
    Then the owners of the data view are the source workspace only

  Scenario: A person who may not change the workspace that owns a thing cannot take it by attaching it as owned
    Given a data store made with the source workspace as its owning workspace
    When a person who holds no workspace permission and is no member of the source workspace joins a workspace as a Contributor and attaches the data store as owned to it
    Then the answer status is 403
    And the answer carries the code Workspaces-100010
    And the owners of the data store are the source workspace only

  # scn4: a stated create read its workspace on a second connection while its unit held locks, a delete's unit waited on it and it on the delete, and the
  # server saw no deadlock: both ran to the command timeout and answered 503 (MSSQL-81010). The workspace is now read before the unit opens.
  Scenario: Data view creates that state a workspace and data set deletes sent together all finish before the command timeout
    Given a data set for data views to show and 5 data sets in the default workspace to delete
    When the person sends 5 data view creates stating the source workspace and the 5 data set deletes at once
    Then every create is answered 201 and every delete 200 or 204, each before the 30 second command timeout
