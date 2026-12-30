@FDW-7503 @P1 @Convention
Feature: Connection names are declared by the host
  The names of the connections a host declares (platform, server, auth) are declared by the host in its configuration schema and nowhere in code. There is no declaration site in source and no default: every reader takes the name from the holder of that connection, and the holder holds only what the host declared.
  Each scenario scans the source files of the public source folder, the same scan the old test made. Converted from PlatformConnectionLiteralTests (3 tests).

  Scenario: No source file writes a connection name literal in code
    When the source files are scanned for connection name literals
    Then no source file writes a connection name literal in code

  Scenario: Every default data store name is read from its holder when asked
    When the source files are scanned for default data store names
    Then every default data store name is read from its holder when asked, never captured at construction

  Scenario: No connection name holder or domain collection has a writable name
    When the source files are scanned for writable connection names
    Then no connection name holder or domain collection has a writable name

  @FDW-10434
  Scenario: Only services that check the caller's tenant ask for the gateway of the host's own services
    When the source files are scanned for the gateway of the host's own services
    Then only the listed services ask for it

  @FDW-10819
  Scenario: Only classes that read a person's own data ask for the main data gateway
    When the source files are scanned for the main data gateway
    Then only the classes that read a person's own data ask for it

  @FDW-10434
  Scenario: No caller chooses a data gateway
    When the source files are scanned for data gateway names
    Then every data gateway is asked for by a constant
