@FDW-10819 @nonparallelizable
Feature: The connection of the platform's own rows is refused to everybody but the platform
  The platform keeps the runs and the messages of every tenant in one data store. Only its own services use the connection of that store: no other data store
  is put on it, and the store itself is neither read nor changed by a person (Connections-120004).

  The seeds keep the runs and the messages in the data store OpsDb, on the connection OpsDb.

  @FDW-10822
  Scenario Outline: A data store on the platform's connection is refused for every role
    When <person> asks for an own data store on the connection OpsDb
    Then the answer status is 409
    And the answer carries the code Connections-120004

    Examples:
      | person                               |
      | a person who may write data stores   |
      | the tenant administrator             |
      | a data engineer                      |
      | a data engineer of the global tenant |
      | the platform administrator           |

  @FDW-10822
  Scenario Outline: The rows of the platform's data store are read by nobody
    When <person> previews <container> of the path <path> of the data store OpsDb
    Then the answer status is 409
    And the answer carries the code Connections-120004

    Examples:
      | person                     | container     | path |
      | the tenant administrator   | ExecutionItem | ops  |
      | a data engineer            | ExecutionItem | ops  |
      | the platform administrator | ExecutionItem | ops  |
      | the tenant administrator   | Message       | msg  |

  @FDW-10822
  Scenario Outline: The platform reads its own rows as before
    When the tenant administrator lists the <rows> of the platform
    Then the answer status is 200
    And the answer is a list

    Examples:
      | rows       |
      | executions |
      | messages   |
