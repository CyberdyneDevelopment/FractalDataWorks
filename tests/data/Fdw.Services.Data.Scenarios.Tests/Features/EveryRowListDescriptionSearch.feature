@FDW-7441 @FDW-8147 @nonparallelizable
Feature: A list that reads every row finds a thing by its descriptions
  A person who searches the schedules, tags, notification lists, server settings, themes, secret managers, authentication flows, the roles of an
  organization, the quality rules or the annotations of a data set finds a thing by its name and by its description, in the list they already use. A
  quality rule is also found by the description of a reference value, and an annotation by the description of a field. A server setting says how far
  the search reaches. Each list still answers every thing it finds, in the shape and order it answers today.

  The schedule, secret manager and annotation lists show no description; the others show each thing's own.

  The secret managers the host was seeded with, and their descriptions, are rows of the system tenant, which row security shows to the system context only
  (FDW-8410, FDW-9246). The secret manager routes read and write them in the platform's scope for a platform administrator, so the list finds a seeded manager
  by its name and by its description; a tenant administrator is refused the list and the manager. The fixture thing of the secret manager list is a seeded MsSql
  manager. A secret manager made through its route, the HashiCorpVault kind with the description inside its configuration, is stamped for the maker's tenant and
  is found by its description; the scenarios make one under a name of its own, because the delete is a soft delete and its rows stay marked deleted.

  The secret manager list asks system:admin, the platform administrator's policy, which no permission grants: its rows are read by a platform
  administrator (FDW_SCENARIO_TOKEN_SECRETS) and not by the person of the Background.

  Each list's thing comes from the fixture script, which states its stored name, the value the list shows it by, a word of its description and, for
  quality rules and annotations, a word of the description of what it contains.

  Background:
    Given a person who may read and change the things the domain lists show
    And the search reach is "Everything"

  Scenario Outline: A list without a search still answers its fixture thing
    Given the fixture thing of the "<list>" list
    When the person lists the "<list>" list
    Then the domain list holds the fixture thing

    Examples:
      | list                 |
      | schedules            |
      | tags                 |
      | notification lists   |
      | server settings      |
      | themes               |
      | secret managers      |
      | authentication flows |
      | organization roles   |
      | quality rules        |
      | annotations          |

  Scenario Outline: A thing is found by its stored name
    Given the fixture thing of the "<list>" list
    When the person searches the "<list>" list for the stored name of its fixture thing
    Then the domain list holds the fixture thing

    Examples:
      | list                 |
      | schedules            |
      | tags                 |
      | notification lists   |
      | server settings      |
      | themes               |
      | secret managers      |
      | authentication flows |
      | organization roles   |
      | quality rules        |
      | annotations          |

  Scenario Outline: A thing is found by its own description, which the list shows
    Given the fixture thing of the "<list>" list
    When the person searches the "<list>" list for a word of its fixture thing's description
    Then the domain list holds the fixture thing
    And the fixture thing shows a description holding that word

    Examples:
      | list                 |
      | tags                 |
      | notification lists   |
      | server settings      |
      | themes               |
      | authentication flows |
      | organization roles   |
      | quality rules        |

  Scenario Outline: A thing is found by its own description, which the list does not show
    Given the fixture thing of the "<list>" list
    When the person searches the "<list>" list for a word of its fixture thing's description
    Then the domain list holds the fixture thing
    And the fixture thing shows no description

    Examples:
      | list        |
      | schedules   |
      | annotations |

  Scenario Outline: A thing is found by the description of what it contains
    Given the fixture thing of the "<list>" list
    When the person searches the "<list>" list for a word of the description of what its fixture thing contains
    Then the domain list holds the fixture thing

    Examples:
      | list          |
      | quality rules |
      | annotations   |

  Scenario Outline: Reaching names only, a description finds nothing and a name still finds
    Given the fixture thing of the "<list>" list
    And the search reach is "Names"
    When the person searches the "<list>" list for a word of its fixture thing's description
    Then the domain list does not hold the fixture thing
    When the person searches the "<list>" list for the stored name of its fixture thing
    Then the domain list holds the fixture thing

    Examples:
      | list                 |
      | schedules            |
      | tags                 |
      | notification lists   |
      | server settings      |
      | themes               |
      | secret managers      |
      | authentication flows |
      | organization roles   |
      | quality rules        |
      | annotations          |

  Scenario Outline: Reaching a thing's own descriptions, what it contains finds nothing
    Given the fixture thing of the "<list>" list
    And the search reach is "Own"
    When the person searches the "<list>" list for a word of the description of what its fixture thing contains
    Then the domain list does not hold the fixture thing
    When the person searches the "<list>" list for a word of its fixture thing's description
    Then the domain list holds the fixture thing

    Examples:
      | list          |
      | quality rules |
      | annotations   |

  Scenario Outline: A word inside a description does not match it exactly
    Given the fixture thing of the "<list>" list
    When the person searches the "<list>" list for a word of its fixture thing's description matching "exact"
    Then the domain list does not hold the fixture thing

    Examples:
      | list                 |
      | tags                 |
      | notification lists   |
      | authentication flows |
      | quality rules        |

  # Server settings, themes, secret managers and authentication flows are the platform's: every tenant reads them, so they have no row here.
  Scenario Outline: A person of another tenant finds nothing by a description
    Given the fixture thing of the "<list>" list
    When a person of another tenant searches the "<list>" list for a word of its fixture thing's description
    Then the domain list does not hold the fixture thing

    Examples:
      | list               |
      | schedules          |
      | tags               |
      | notification lists |
      | quality rules      |
      | annotations        |

  # The organization is the tenant's own: an organization of another tenant reads as missing to a person of this one, with the answer a missing organization gives, not an empty list.
  Scenario: A person of another tenant reads the organization of the organization roles as missing
    Given the fixture thing of the "organization roles" list
    When a person of another tenant searches the "organization roles" list for a word of its fixture thing's description
    Then the answer status is 404
    And the answer carries the code AUTHORIZATION-32750

  # A list that reads every match reads every match's text: a broken description among them fails the whole answer, as it does today.
  @broken-parts
  Scenario Outline: A description with a part missing fails the list that shows it
    Given the broken fixture thing of the "<list>" list
    When the person searches the "<list>" list for the stored name of its fixture thing
    Then the answer carries the code Descriptions-91400

    Examples:
      | list                 |
      | tags                 |
      | server settings      |
      | themes               |
      | authentication flows |
      | organization roles   |
      | quality rules        |

  # Known limit of 1.8.1 (FDW-8144, Release-Supervisor's ruling of 23:58 CST 12-06): GET /notifications/lists answers 502 NOTIFICATION-71030 for a broken description, not Descriptions-91400.
  # It came from the outline "A description with a part missing fails the list that shows it" above, as its row 'notification lists', and has the outline's steps with that value written in, so that it can carry the tag
  # (a tag on an Examples row is no trait). It goes back into that outline as a row when FDW-8144's fix lands.
  @broken-parts @known-limit-FDW-8144
  Scenario: A description with a part missing fails the list that shows it: notification lists
    Given the broken fixture thing of the "notification lists" list
    When the person searches the "notification lists" list for the stored name of its fixture thing
    Then the answer carries the code Descriptions-91400

  @broken-parts
  Scenario Outline: A list that shows no description is not failed by a broken one
    Given the broken fixture thing of the "<list>" list
    When the person searches the "<list>" list for the stored name of its fixture thing
    Then the domain list holds the fixture thing
    And the answer carries no code Descriptions-91400

    Examples:
      | list        |
      | schedules   |

  # Known limit of 1.8.1 (FDW-8144, Release-Supervisor's ruling of 23:58 CST 12-06): the annotations list answers [] for the fixture annotation; the rig or the route is not yet read.
  # It came from the outline "A list that shows no description is not failed by a broken one" above, as its row 'annotations', and has the outline's steps with that value written in, so that it can carry the tag
  # (a tag on an Examples row is no trait). It goes back into that outline as a row when FDW-8144's fix lands.
  @broken-parts @known-limit-FDW-8144
  Scenario: A list that shows no description is not failed by a broken one: annotations
    Given the broken fixture thing of the "annotations" list
    When the person searches the "annotations" list for the stored name of its fixture thing
    Then the domain list holds the fixture thing
    And the answer carries no code Descriptions-91400

  # A table that cannot be read is the store's own failure, with the store's code, and not a failure of the list's own (FDW-8484).
  # Fixture/hold-organization-roles-lock.sql holds the table while this runs. The code is the first failure message the store gives: the connection's command timeout, MSSQL-81010
  # (Transient, 503); its query timeout, MSSQL-81001, follows it, and a route's answer takes the first message's number (FDW-8883).
  @unavailable-store
  Scenario: The organization roles list answers the store's own failure when its table cannot be read
    Given the organization roles table is held by the fixture
    When the person lists the "organization roles" list
    Then the answer status is 503
    And the answer carries the code MSSQL-81010
    And the answer carries no code AUTHORIZATION-72750

  # Known limit of 1.8.1 (FDW-8144, Release-Supervisor's ruling of 00:12 CST 12-07): the README's step for this window switches DescriptionLanguage off, and from then
  # on every server-setting PATCH answers 500 (Descriptions-61400), this Background's search reach step and the PATCH that would switch it back on included,
  # and the next start fails (DATA-91017). Every row fails the same way, so the outline carries the tag. It cannot pass on 1.8.1 as written; it is untagged when FDW-8144's fix lands.
  @no-language @known-limit-FDW-8144
  Scenario Outline: With no description language, a search of descriptions fails
    Given a host that states no description language
    And the fixture thing of the "<list>" list
    When the person searches the "<list>" list for a word of its fixture thing's description
    Then the answer carries the code Descriptions-61400

    Examples:
      | list                 |
      | schedules            |
      | tags                 |
      | notification lists   |
      | server settings      |
      | themes               |
      | secret managers      |
      | authentication flows |
      | organization roles   |
      | quality rules        |
      | annotations          |

  @categories
  Scenario: A category is found with every category above it, which is answered as not found
    Given the fixture thing of the "categories" list
    When the person searches the "categories" list for a word of its fixture thing's description
    Then the domain list holds the fixture thing
    And the fixture thing is answered as found
    And the category above the fixture thing is answered, and not as found

  @categories
  Scenario: A category is found by its stored name, and a reach of names only finds nothing by its description
    Given the fixture thing of the "categories" list
    And the search reach is "Names"
    When the person searches the "categories" list for the stored name of its fixture thing
    Then the domain list holds the fixture thing
    When the person searches the "categories" list for a word of its fixture thing's description
    Then the domain list does not hold the fixture thing

  # The escalation policy list is read under datasets:write, which does not read escalation policy descriptions, and it shows none: it searches names only.
  @escalation-policies
  Scenario: An escalation policy is found by its name and never by its description
    Given the fixture thing of the "escalation policies" list
    When the person searches the "escalation policies" list for the stored name of its fixture thing
    Then the domain list holds the fixture thing
    When the person searches the "escalation policies" list for a word of its fixture thing's description
    Then the domain list does not hold the fixture thing

  @secret-managers
  Scenario: A secret manager made through its route is found by a word of its description, which the list does not show
    Given in the "secret managers" list a thing "vault" with the description "Keeps the {alpha} vault"
    When the person searches the "secret managers" list for "{alpha}"
    Then the domain list answers exactly "vault"
    And the listed "vault" shows no description

  @secret-managers
  Scenario: A secret manager made through its route is found by its name, and a reach of names only finds nothing by its description
    Given the search reach is "Names"
    And in the "secret managers" list a thing "vault" with the description "Keeps the {alpha} vault"
    When the person searches the "secret managers" list for the name of "vault"
    Then the domain list answers exactly "vault"
    When the person searches the "secret managers" list for "{alpha}"
    Then the domain list answers nothing

  # The seeded secret managers and their descriptions are rows of the system tenant (FDW-8410, FDW-9246). A platform administrator's list reads them in the platform's
  # scope (Release-Supervisor's ruling on FDW-9246), so a seeded manager is found by its name and, since that scope reads its description too, by a word of it.
  @secret-managers
  Scenario: A seeded secret manager is found by its name and by its description
    Given the fixture thing of the "secret managers" list
    When the person searches the "secret managers" list for the stored name of its fixture thing
    Then the domain list holds the fixture thing
    When the person searches the "secret managers" list for a word of its fixture thing's description
    Then the domain list holds the fixture thing

  # A tenant administrator holds the Admin role in a tenant that is not the global one: not a platform administrator, so the routes' policy (system:admin) refuses it,
  # and the row policy would show it no system-tenant manager besides. It lists none of the seeded managers and cannot read one by its name.
  @secret-managers
  Scenario: A tenant administrator lists none of the seeded secret managers and cannot read one by its name
    Given the fixture thing of the "secret managers" list
    When a tenant administrator lists the "secret managers" list
    Then the answer status is 403
    When a tenant administrator reads the fixture thing of the "secret managers" list by its name
    Then the answer status is 403

  # A platform administrator's change of a seeded manager is written in the platform's scope for the manager's own tenant: a new version under the same id, which the
  # next read answers. The change raises the stored command timeout, a setting read at use, so the platform's reads of secrets go on as before.
  @secret-managers
  Scenario: A platform administrator's change of a seeded secret manager lands as a new version of it
    Given the fixture thing of the "secret managers" list
    When the platform administrator changes the command timeout of the fixture thing of the "secret managers" list
    Then the answer status is 200
    And the fixture thing of the "secret managers" list, read by its name, keeps its id and shows the changed command timeout
