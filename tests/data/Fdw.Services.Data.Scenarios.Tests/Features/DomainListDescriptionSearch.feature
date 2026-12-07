@FDW-7441 @FDW-8145 @nonparallelizable
Feature: A domain list finds a thing by its descriptions
  A person who searches the pipelines, scripts, webhooks, calculations, notifications, notification rules, roles, permissions or identities finds a
  thing by its name and by its description, in the list they already use, and a pipeline also by the description of a parameter. A server setting says
  how far the search reaches. The pipeline and identity lists show no description; the others show each thing's own.

  A description is stored in parts. A search finds a text inside any one part and misses a text that crosses the boundary between two parts.

  Words in braces, such as {alpha}, stand for a text no other thing holds, made for the scenario that uses it.

  Background:
    Given a person who may read and change the things the domain lists show
    And the search reach is "Everything"

  Scenario Outline: A thing is found by its name and keeps its row without a description
    Given in the "<list>" list a thing "plain" with no description
    When the person searches the "<list>" list for the name of "plain"
    Then the domain list answers exactly "plain"
    And the listed "plain" shows no description

    Examples:
      | list               |
      | pipelines          |
      | scripts            |
      | webhooks           |
      | calculations       |
      | notifications      |
      | notification rules |
      | roles              |
      | identities         |

  Scenario: A role is found by its display name
    Given in the "roles" list a thing "shown" with the display name "Keeper {alpha}"
    When the person searches the "roles" list for "{alpha}"
    Then the domain list answers exactly "shown"

  Scenario Outline: A thing is found by its own description, which the list shows
    Given in the "<list>" list a thing "ledger" with the description "The {alpha} ledger"
    When the person searches the "<list>" list for "{alpha}"
    Then the domain list answers exactly "ledger"
    And the listed "ledger" shows the description "The {alpha} ledger"

    Examples:
      | list               |
      | scripts            |
      | webhooks           |
      | calculations       |
      | notifications      |
      | notification rules |
      | roles              |

  Scenario Outline: A thing is found by its own description, which the list does not show
    Given in the "<list>" list a thing "ledger" with the description "The {alpha} ledger"
    When the person searches the "<list>" list for "{alpha}"
    Then the domain list answers exactly "ledger"
    And the listed "ledger" shows no description

    Examples:
      | list       |
      | pipelines  |
      | identities |

  Scenario: A permission is found by its name and by its description, which the list shows
    When the person searches the "permissions" list for the name of the fixture permission
    Then the domain list holds the fixture permission
    When the person searches the "permissions" list for a word of the fixture permission's description
    Then the domain list holds the fixture permission
    And the fixture permission shows a description holding that word

  Scenario: A pipeline is found by the description of a parameter it declares
    Given in the "pipelines" list a thing "runs" whose parameter is described as "Counts the {beta} rows"
    When the person searches the "pipelines" list for "{beta}"
    Then the domain list answers exactly "runs"

  Scenario Outline: Reaching names only, a description finds nothing
    Given in the "<list>" list a thing "ledger" with the description "The {alpha} ledger"
    And the search reach is "Names"
    When the person searches the "<list>" list for "{alpha}"
    Then the domain list answers nothing
    When the person searches the "<list>" list for the name of "ledger"
    Then the domain list answers exactly "ledger"

    Examples:
      | list               |
      | pipelines          |
      | scripts            |
      | webhooks           |
      | calculations       |
      | notifications      |
      | notification rules |
      | roles              |
      | identities         |

  Scenario: Reaching names only, a permission is not found by its description
    Given the search reach is "Names"
    When the person searches the "permissions" list for a word of the fixture permission's description
    Then the domain list does not hold the fixture permission

  Scenario: Reaching its own descriptions, a pipeline is not found by a parameter's
    Given in the "pipelines" list a thing "ledger" with the description "The {alpha} ledger"
    And in the "pipelines" list a thing "runs" whose parameter is described as "Counts the {beta} rows"
    And the search reach is "Own"
    When the person searches the "pipelines" list for "{alpha}"
    Then the domain list answers exactly "ledger"
    When the person searches the "pipelines" list for "{beta}"
    Then the domain list answers nothing

  Scenario Outline: Reaching its own descriptions, a thing is found by its own
    Given in the "<list>" list a thing "ledger" with the description "The {alpha} ledger"
    And the search reach is "Own"
    When the person searches the "<list>" list for "{alpha}"
    Then the domain list answers exactly "ledger"

    Examples:
      | list               |
      | scripts            |
      | webhooks           |
      | calculations       |
      | notifications      |
      | notification rules |
      | roles              |
      | identities         |

  Scenario Outline: The three ways of matching over a description of one part
    Given in the "<list>" list a thing "ledger" with the description "{alpha} counts {beta}"
    When the person searches the "<list>" list for "counts {beta}" matching "contains"
    Then the domain list answers exactly "ledger"
    When the person searches the "<list>" list for "{alpha}" matching "startsWith"
    Then the domain list answers exactly "ledger"
    When the person searches the "<list>" list for "counts {beta}" matching "startsWith"
    Then the domain list answers nothing
    When the person searches the "<list>" list for "{alpha} counts {beta}" matching "exact"
    Then the domain list answers exactly "ledger"
    When the person searches the "<list>" list for "{alpha} counts" matching "exact"
    Then the domain list answers nothing

    Examples:
      | list               |
      | pipelines          |
      | scripts            |
      | webhooks           |
      | calculations       |
      | notifications      |
      | notification rules |
      | roles              |
      | identities         |

  # The routes of roles, notification rules and permissions refuse a description long enough to be stored in two parts at the default part length,
  # so their two-part descriptions are made by the fixture (the next scenario).
  Scenario Outline: A description of two parts is found inside each part, and the part rules hold
    Given in the "<list>" list a thing "long" whose description fills its first part from {head} and then reads "{beta} {gamma}"
    When the person searches the "<list>" list for "{beta}" matching "contains"
    Then the domain list answers exactly "long"
    When the person searches the "<list>" list for "{gamma}" matching "contains"
    Then the domain list answers exactly "long"
    When the person searches the "<list>" list for "{head}" matching "startsWith"
    Then the domain list answers exactly "long"
    When the person searches the "<list>" list for "{beta}" matching "startsWith"
    Then the domain list answers nothing
    When the person searches the "<list>" list for the first part of "long" matching "exact"
    Then the domain list answers nothing
    When the person searches the "<list>" list for the text across the first boundary of "long"
    Then the domain list answers nothing

    Examples:
      | list          |
      | pipelines     |
      | scripts       |
      | webhooks      |
      | calculations  |
      | notifications |
      | identities    |

  @two-parts-fixture
  Scenario Outline: The part rules hold over the two parts the fixture made
    Given the thing of the "<list>" list whose description the fixture stored in two parts
    When the person searches the "<list>" list for the start of the second part matching "contains"
    Then the domain list holds the two-part thing
    When the person searches the "<list>" list for the start of the second part matching "startsWith"
    Then the domain list does not hold the two-part thing
    When the person searches the "<list>" list for the first part of the fixture's description matching "startsWith"
    Then the domain list holds the two-part thing
    When the person searches the "<list>" list for the first part of the fixture's description matching "exact"
    Then the domain list does not hold the two-part thing
    When the person searches the "<list>" list for the text across the fixture's boundary matching "contains"
    Then the domain list does not hold the two-part thing

    Examples:
      | list               |
      | notification rules |
      | roles              |
      | permissions        |

  Scenario Outline: Paging and the total count things
    Given in the "<list>" list a thing "first" with the description "A {delta} thing"
    And in the "<list>" list a thing "second" with the description "Another {delta} thing"
    And in the "<list>" list a thing "third" with the description "One more {delta} thing"
    When the person searches the "<list>" list for "{delta}" taking 2 with the total
    Then the page holds 2 things of a total of 3 and says more follow
    When the person searches the "<list>" list for "{delta}" skipping 2 and taking 2 with the total
    Then the page holds 1 things of a total of 3 and says no more follow

    Examples:
      | list               |
      | pipelines          |
      | scripts            |
      | webhooks           |
      | calculations       |
      | notifications      |
      | notification rules |
      | roles              |
      | identities         |

  Scenario: A page of one thing counts a pipeline once, however many of its descriptions match
    Given in the "pipelines" list a thing "twice" with the description "A {delta} pipeline" whose parameter is described as "A {delta} parameter"
    When the person searches the "pipelines" list for "{delta}" taking 2 with the total
    Then the page holds 1 things of a total of 1 and says no more follow

  Scenario Outline: A changed description is seen by the next search
    Given in the "<list>" list a thing "ledger" with the description "The {alpha} ledger"
    When the person searches the "<list>" list for "{alpha}"
    Then the domain list answers exactly "ledger"
    When the person changes the description of "ledger" in the "<list>" list to "The {beta} ledger"
    And the person searches the "<list>" list for "{beta}"
    Then the domain list answers exactly "ledger"
    When the person searches the "<list>" list for "{alpha}"
    Then the domain list answers nothing

    Examples:
      | list         |
      | pipelines    |
      | scripts      |
      | webhooks     |
      | calculations |
      | roles        |

  Scenario Outline: A person of another tenant finds nothing by a description
    Given in the "<list>" list a thing "ledger" with the description "The {alpha} ledger"
    When a person of another tenant searches the "<list>" list for "{alpha}"
    Then the domain list answers nothing

    Examples:
      | list               |
      | pipelines          |
      | scripts            |
      | webhooks           |
      | calculations       |
      | notifications      |
      | notification rules |
      | roles              |
      | identities         |

  Scenario Outline: A search and a tag are both answered by the list, and the total counts what the list shows
    Given in the "<list>" list a thing "tagged" with the description "A {alpha} thing"
    And in the "<list>" list a thing "other" with the description "Another {alpha} thing"
    And "tagged" in the "<list>" list carries the fixture tag
    When the person searches the "<list>" list for "{alpha}" under the fixture tag with the total
    Then the domain list answers exactly "tagged"
    And the total of the page is 1

    Examples:
      | list         |
      | pipelines    |
      | calculations |

  @broken-parts
  Scenario Outline: A description with a part missing fails the page that shows it, and only that page
    Given the thing of the "<list>" list whose description the fixture broke
    And in the "<list>" list a thing "sound" with the description "A {alpha} thing"
    When the person searches the "<list>" list for the name of the broken thing
    Then the answer carries the code Descriptions-91400
    When the person searches the "<list>" list for the name of "sound"
    Then the domain list answers exactly "sound"
    And the answer carries no code Descriptions-91400

    Examples:
      | list               |
      | scripts            |
      | webhooks           |
      | calculations       |
      | notifications      |
      | roles              |

  # Known limit of 1.8.1 (FDW-8144, Release-Supervisor's ruling of 23:58 CST 12-06): POST /notifications/rules answers 500 Descriptions-91400 for ANOTHER rule's broken description, so a create fails on a row it does not write.
  # It came from the outline "A description with a part missing fails the page that shows it, and only that page" above, as its row 'notification rules', and has the outline's steps with that value written in, so that it can carry the tag
  # (a tag on an Examples row is no trait). It goes back into that outline as a row when FDW-8144's fix lands.
  @broken-parts @known-limit-FDW-8144
  Scenario: A description with a part missing fails the page that shows it, and only that page: notification rules
    Given the thing of the "notification rules" list whose description the fixture broke
    And in the "notification rules" list a thing "sound" with the description "A {alpha} thing"
    When the person searches the "notification rules" list for the name of the broken thing
    Then the answer carries the code Descriptions-91400
    When the person searches the "notification rules" list for the name of "sound"
    Then the domain list answers exactly "sound"
    And the answer carries no code Descriptions-91400

  @broken-parts
  Scenario: A permission whose description has a part missing fails the page that shows it
    Given the thing of the "permissions" list whose description the fixture broke
    When the person searches the "permissions" list for the name of the broken thing
    Then the answer carries the code Descriptions-91400

  @broken-parts
  Scenario Outline: A list that shows no description still finds a thing whose parts are broken
    Given the thing of the "<list>" list whose description the fixture broke
    When the person searches the "<list>" list for the name of the broken thing
    Then the domain list holds the broken thing
    And the answer carries no code Descriptions-91400

    Examples:
      | list       |
      | pipelines  |

  # Known limit of 1.8.1 (FDW-8144, Release-Supervisor's ruling of 23:58 CST 12-06): the fixture identity is made by the secrets person in the global tenant (FDW-9223 lets only a platform administrator state a secret reference), so the lists person cannot see it; the README and FDW-9223 disagree on who makes it.
  # It came from the outline "A list that shows no description still finds a thing whose parts are broken" above, as its row 'identities', and has the outline's steps with that value written in, so that it can carry the tag
  # (a tag on an Examples row is no trait). It goes back into that outline as a row when FDW-8144's fix lands.
  @broken-parts @known-limit-FDW-8144
  Scenario: A list that shows no description still finds a thing whose parts are broken: identities
    Given the thing of the "identities" list whose description the fixture broke
    When the person searches the "identities" list for the name of the broken thing
    Then the domain list holds the broken thing
    And the answer carries no code Descriptions-91400

  # Known limit of 1.8.1 (FDW-8144, Release-Supervisor's ruling of 00:12 CST 12-07): the README's step for this window switches DescriptionLanguage off, and from then
  # on every server-setting PATCH answers 500 (Descriptions-61400), this Background's search reach step and the PATCH that would switch it back on included,
  # and the next start fails (DATA-91017). It cannot pass on 1.8.1 as written; it is untagged when FDW-8144's fix lands.
  @no-language @known-limit-FDW-8144
  Scenario: With no description language, a search of identity descriptions fails
    Given a host that states no description language
    When the person searches the "identities" list for "{alpha}"
    Then the answer carries the code Descriptions-61400
