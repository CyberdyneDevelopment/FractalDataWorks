@FDW-10672
Feature: What a workspace holds, its roles and the workspace templates are read and changed through their routes
  Nine routes: the types of item of the server, the items of a workspace by type, an item type allowed and removed, a role saved and deleted, and the templates listed, saved and
  deleted. After each change the workspace or the list of templates is read again, so a route that answers and changes nothing fails.

  Scenario: The server lists the types of item a workspace may hold
    When the person lists the types of item a workspace may hold
    Then the answer status is 200
    And the types of item include DataStore, which can be owned and promoted
    And the types of item do not include DataPath, which is part of a data store

  Scenario: A type of item is removed from a workspace and allowed again
    Given a Data development workspace as the source and a Data workspace as the target
    When the person removes the item type Calculation from the source workspace
    Then the answer status is 204
    And the source workspace may not hold the item type Calculation
    When the person allows the item type Calculation in the source workspace
    Then the answer status is 204
    And the source workspace may hold the item type Calculation

  Scenario: A type of item that a workspace holds an item of is not removed
    Given a Data development workspace as the source and a Data workspace as the target
    And a data store made with the source workspace as its owning workspace
    When the person removes the item type DataStore from the source workspace
    Then the answer status is 409
    And the source workspace may hold the item type DataStore

  Scenario: The items of a workspace are listed by their type
    Given a Data development workspace as the source and a Data workspace as the target
    And a data store made with the source workspace as its owning workspace
    When the person lists the DataStore items of the source workspace
    Then the answer status is 200
    And the only item listed is the data store
    When the person lists the Pipeline items of the source workspace
    Then the answer status is 200
    And no item is listed

  @FDW-10692
  Scenario: The documents of the default workspace of an organization are listed
    Given the default workspace that the seeds made for the organization, whose id is not a UUIDv7
    When the person lists the Document items of the default workspace
    Then the answer status is 200

  Scenario: A role is added to a workspace, changed and deleted
    Given a Data development workspace as the source and a Data workspace as the target
    When the person saves the role Reviewer of the source workspace, which may view and read DataSet items
    Then the answer status is 200
    And the role Reviewer of the source workspace has the rights "DataSet: view, read"
    When the person saves the role Reviewer of the source workspace, which may view Pipeline items
    Then the answer status is 200
    And the role Reviewer of the source workspace has the rights "Pipeline: view"
    When the person deletes the role Reviewer of the source workspace
    Then the answer status is 204
    And the source workspace has no role Reviewer

  Scenario: A workspace template is saved, changed and deleted
    When a tenant administrator saves a workspace template that holds the item type DataSet
    Then the answer status is 200
    And the templates list it as the tenant's own, with the item type DataSet
    When a tenant administrator saves a workspace template that holds the item type Pipeline
    Then the answer status is 200
    And the templates list it as the tenant's own, with the item type Pipeline
    When a tenant administrator deletes the workspace template
    Then the answer status is 204
    And the templates do not list it

  @FDW-10689
  Scenario: A tenant has its own version of a shared workspace template
    Given a shared workspace template that holds the item type DataSet
    And the templates list it as a shared one, with the item type DataSet
    When a tenant administrator saves a workspace template that holds the item type Pipeline
    Then the answer status is 200
    And the templates list it as the tenant's own, with the item type Pipeline
    And the shared workspace template is unchanged
    When a tenant administrator saves a workspace template that holds the item type Calculation
    Then the answer status is 200
    And the templates list it as the tenant's own, with the item type Calculation
    And the shared workspace template is unchanged
    When a tenant administrator deletes the workspace template
    Then the answer status is 204
    And the templates list it as a shared one, with the item type DataSet
    And the shared workspace template is unchanged
