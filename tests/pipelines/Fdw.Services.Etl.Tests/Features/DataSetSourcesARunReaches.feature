@FDW-8247 @P0 @Security
Feature: What the start of a run judges for the sources of a data set it reads or writes
  A source of a data set is read from the data store it states, on the connection that serves that store. A connection name the source
  may also state is not used by the read. So the start of a run judges each source's data store and the store's own connection, each with
  the permission the run needs, and never the connection the source states. A source that states no data store cannot be read, and
  the start refuses it with its own code.

  Background:
    Given the data store "Feeds" is served by the connection "FeedsDb"

  Scenario: A source that states its data store alone may start, judged on the store and the store's connection
    Given the data set "Orders" has one source, "Main", that states the data store "Feeds" and no connection
    And the run acts with roles that carry "datasets:read", "datastores:read" and "connections:read"
    And the connection "FeedsDb" is visible to the caller
    When a run that reads the data set "Orders" is started
    Then the run may start

  Scenario: Roles without the permission on the store's connection may not start, and the reason gives that connection
    Given the data set "Orders" has one source, "Main", that states the data store "Feeds" and no connection
    And the run acts with roles that carry "datasets:read" and "datastores:read"
    And the connection "FeedsDb" is visible to the caller
    When a run that reads the data set "Orders" is started
    Then the run may not start, the reason saying "the roles do not carry connections:read, which reading connection 'FeedsDb' of data store 'Feeds' needs"

  Scenario: A store's connection the caller cannot see may not start, and the reason gives that connection
    Given the data set "Orders" has one source, "Main", that states the data store "Feeds" and no connection
    And the run acts with roles that carry "datasets:read", "datastores:read" and "connections:read"
    And the connection "FeedsDb" is not visible to the caller
    When a run that reads the data set "Orders" is started
    Then the run may not start, the reason naming the connection of the data store "Feeds"

  Scenario: A source that states its store and another connection the caller sees is still judged on the store's own connection
    Given the data set "Orders" has one source, "Main", that states the data store "Feeds" and the connection "Other"
    And the run acts with roles that carry "datasets:read", "datastores:read" and "connections:read"
    And the connection "Other" is visible to the caller
    And the connection "FeedsDb" is not visible to the caller
    When a run that reads the data set "Orders" is started
    Then the run may not start, the reason naming the connection of the data store "Feeds"

  Scenario: A run that writes needs the write permission on the store's connection
    Given the data set "Orders" has one source, "Main", that states the data store "Feeds" and no connection
    And the run acts with roles that carry "datasets:write", "datastores:write" and "connections:read"
    And the connection "FeedsDb" is visible to the caller
    When a run that writes the data set "Orders" is started
    Then the run may not start, the reason saying "the roles do not carry connections:write, which writing connection 'FeedsDb' of data store 'Feeds' needs"

  Scenario: A source that states neither a data store nor a connection may not start, with its own code
    Given the data set "Orders" has one source, "Main", that states no data store and no connection
    And the run acts with roles that carry "datasets:read", "datastores:read" and "connections:read"
    When a run that reads the data set "Orders" is started
    Then the run may not start, with the code "PipelineRunSourceNamesNoDataStore" and the reason saying "source 'Main' of data set 'Orders' states no data store"

  Scenario: A source that states a connection and no data store may not start, with the same code
    Given the data set "Orders" has one source, "Main", that states the connection "Other" and no data store
    And the run acts with roles that carry "datasets:read", "datastores:read" and "connections:read"
    And the connection "Other" is visible to the caller
    When a run that reads the data set "Orders" is started
    Then the run may not start, with the code "PipelineRunSourceNamesNoDataStore" and the reason saying "source 'Main' of data set 'Orders' states no data store"

  Scenario: A data store whose row states no connection may not start
    Given the data store "Bare" is served by no connection
    And the data set "Orders" has one source, "Main", that states the data store "Bare" and no connection
    And the run acts with roles that carry "datasets:read", "datastores:read" and "connections:read"
    When a run that reads the data set "Orders" is started
    Then the run may not start, the reason saying "data store 'Bare' states no connection"

  Scenario: A lookup of the store's connection that broke is the start's answer and not a refusal
    Given the data set "Orders" has one source, "Main", that states the data store "Feeds" and no connection
    And the run acts with roles that carry "datasets:read", "datastores:read" and "connections:read"
    And the lookup of the connection "FeedsDb" breaks
    When a run that reads the data set "Orders" is started
    Then the run's start fails with "the lookup broke" and is not a refusal

  @FDW-10803
  Scenario: A run that writes a data set reaches its start on a server that states no DescriptionLanguage
    # The start reads the data set record-only (WithoutFilledMembers), so it does not resolve the description text and does not
    # need a DescriptionLanguage. A read that filled member text would fail here; the run reaching its start proves the read is lean.
    Given the data set "Orders" has one source, "Main", that states the data store "Feeds" and no connection
    And the run acts with roles that carry "datasets:write", "datastores:write" and "connections:write"
    And the connection "FeedsDb" is visible to the caller
    And the server states no DescriptionLanguage, so a read that fills member text fails
    When a run that writes the data set "Orders" is started
    Then the run may start
