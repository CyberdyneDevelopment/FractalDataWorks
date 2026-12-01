@FDW-8232
Feature: A value for the whole server is written only from the global tenant
  A server setting and the default theme are in force for every tenant, so they are written only by a person acting in the global tenant. A
  named tenant's administrator holds the permissions of those routes in its tenant, and is refused with a code, and nothing is stored; a value written
  from the global tenant is read by every tenant.

  @server-setting-new
  Scenario: A named tenant's administrator cannot create a server setting
    When a named tenant's administrator creates the server setting "Fdw8232Probe"
    Then the answer is 403 with the code "102950"
    And the global tenant reads no server setting "Fdw8232Probe"

  @server-setting-shared
  Scenario: A named tenant's administrator cannot change a server setting the server holds
    When a named tenant's administrator sets the server setting "InMemoryJoinIgnoresCase" to "false"
    Then the answer is 403 with the code "102950"

  @server-setting-global
  Scenario: A server setting written from the global tenant is read by a named tenant
    When the global tenant sets the server setting "InMemoryJoinIgnoresCase" to "false"
    Then a named tenant's administrator reads "false" for the server setting "InMemoryJoinIgnoresCase"

  @theme-default-move
  Scenario: A named tenant's administrator cannot make a theme the default
    When a named tenant's administrator makes another theme the default
    Then the answer is 403 with the code "102951"
    And the default theme is the one it was

  @theme-default-update
  Scenario: A named tenant's administrator cannot rewrite the default theme
    When a named tenant's administrator rewrites the default theme
    Then the answer is 403 with the code "102951"

  # A refusal on the theme routes reaches the caller with its own code and status, not a 500 (the dev run scen-8232-shared-170c answered
  # @theme-default-update with 500): a create whose name is taken is the create route's refusal anyone can bring about.
  @theme-create-taken
  Scenario: A theme name already taken answers its own code
    When the global tenant creates a theme with the default theme's name
    Then the answer is 409 with the code "UITHEMESANSWERS-40001"

  @theme-default-global
  Scenario: A default theme set from the global tenant is read by a named tenant
    When the global tenant makes another theme the default
    Then a named tenant's administrator reads that theme as the default
