@FDW-8858 @P1
Feature: The reads made before a key's owner is known run in the system's own context
  An accepted key is let in only after the host has read what it needs about the key: the tenant its owner acts in, the API key service's own
  row and the owner. None of those reads has a caller yet. Each runs in the system's own context, so none opens its connection with no
  context at all and writes the warning that says a connection was opened as the deny principal.

  Scenario Outline: Every read made for an accepted key runs in the system's own context
    Given a user who holds the permission "connections:read"
    And the user has <a key>
    When a request presents <the key>
    Then the request is signed in as the user
    And the tenant, the service's own row and the owner were each read in the system's own context
    And no caller is left in place after the read

    Examples:
      | a key                                    | the key                   |
      | an agent key labelled "claude on devbox" | the agent key             |
      | a personal access token                  | the personal access token |

  Scenario: A key in no kind's format is refused before anything is read
    When a request presents a key in no kind's format
    Then the request is refused with status 401
    And nothing was read in the system's own context
