@FDW-6261
Feature: A saved Read data options step keeps the settings it states
  A step is stored by the generated mapper, which writes and reads a setting under the column of its own name. A setting with no column of that name is lost
  on save, and the step's run then refuses it, naming the setting.

  Scenario: The three settings of a Read data options step survive a read and a write
    Given a stored row of a Read data options step with the options data store "Settings", the options container "data.DataConfigurationRule" and the option values container "data.DataConfigurationRuleValue"
    When the row is read into a step and the step is written back
    Then the step states the options data store "Settings", the options container "data.DataConfigurationRule" and the option values container "data.DataConfigurationRuleValue"
    And the written step carries the three under the columns "OptionsDataStore", "OptionsContainer" and "OptionValuesContainer"

  Scenario: Every stored setting of a step is a column of its table
    Given the table file of the components of a pipeline
    When the stored settings of a step are listed
    Then every one is a column of that table under its own name
