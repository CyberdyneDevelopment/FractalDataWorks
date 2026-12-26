@FDW-10801 @nonparallelizable
Feature: A connection that serves a purpose is refused as a data store's connection
  A platform administrator grants a connection for a purpose, such as keeping the document records of an organization. The service of that purpose is the
  only way to it from then on: no data store is put on it, and a data store that is on it already is neither read nor changed (Connections-120002).

  The seeds grant the connection DocumentRecordsDb for document records and make E2E_Conn_Alpha an ordinary connection.

  @FDW-10816
  Scenario Outline: A data store on such a connection is refused for every role
    When <person> makes a data store on the connection DocumentRecordsDb
    Then the answer status is 409
    And the answer carries the code Connections-120002

    Examples:
      | person                               |
      | a person who may write data stores   |
      | the tenant administrator             |
      | a data engineer                      |
      | a data engineer of the global tenant |
      | the platform administrator           |

  @FDW-10816
  Scenario: An abstract data store is not connected to such a connection
    Given an abstract data store
    When the tenant administrator connects the data store to the connection DocumentRecordsDb
    Then the answer status is 409
    And the answer carries the code Connections-120002

  @FDW-10816
  Scenario Outline: The schema of such a connection is neither read nor changed
    When <person> <asks> of the connection DocumentRecordsDb
    Then the answer status is 409
    And the answer carries the code Connections-120002

    Examples:
      | person                     | asks                 |
      | the tenant administrator   | reads the schema     |
      | the platform administrator | reads the schema     |
      | the tenant administrator   | makes a table        |
      | the platform administrator | makes a table        |

  @FDW-10816
  Scenario Outline: A data store from before the grant is refused too
    Given a data store on the connection E2E_Conn_Alpha
    And the platform administrator grants the connection E2E_Conn_Alpha for document records
    When <person> <asks> of the data store
    Then the answer status is 409
    And the answer carries the code Connections-120002

    Examples:
      | person                     | asks                 |
      | the tenant administrator   | previews a container |
      | a data engineer            | previews a container |
      | the tenant administrator   | discovers the tables |
      | the tenant administrator   | saves a new path     |
