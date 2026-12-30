-- FDW-6332 (FDW-6339): one value of a data configuration rule. The values are the ones picked from the rule's container column, in the order
-- the person gave them. A kind of selection that takes one value is a list of one; "between" is two values in order. What the values mean
-- is the consumer's decision, so nothing here says.
-- Kind says what the value is: a literal (Value is stated) or a parameter (Parameter names a run parameter that supplies it when the
-- consumer runs); exactly one of the two is stated, which the service enforces with a coded refusal for each reason, so there is no CHECK
-- here. A parameter that is not given when it is needed is a failure that names it; nothing defaults it.
-- Name and Abbreviation are optional text; there is no property. The description of a value is not a column (FDW-6208): it is a row of catalog.Description, owned by the rule.
-- DataConfigurationRuleId is the rule's durable Id, not its RowId, so a change to the rule (a new current row under the same Id) leaves its
-- values where they are. There is deliberately NO FOREIGN KEY: the rule's Id is unique only through a filtered index (one current row per Id),
-- which a foreign key cannot reference (as data.WorkspaceResource found); the owner-by-Id cascade keeps a rule's values with it.
-- Versioning and soft delete are as for the rule: a change closes the current row and inserts a new current row under the same Id; a remove marks
-- IsDeleted. Why no DEFAULT on Id: the application mints it (Guid.CreateVersion7).
CREATE TABLE data.DataConfigurationRuleValue
    (
         RowId                    INT IDENTITY(1,1) NOT NULL
        ,Id                       UNIQUEIDENTIFIER   NOT NULL
        ,DataConfigurationRuleId  UNIQUEIDENTIFIER   NOT NULL
        ,Kind                     VARCHAR(20)       NOT NULL
        ,[Value]                  VARCHAR(400)      NULL
        ,Parameter                VARCHAR(128)      NULL
        ,[Name]                   VARCHAR(200)      NULL
        ,Abbreviation             VARCHAR(20)       NULL
        ,Ordinal                  INT                NOT NULL
        ,TenantId                 UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId        UNIQUEIDENTIFIER   NULL
        ,IsCurrent                BIT                NOT NULL DEFAULT 1
        ,IsDeleted                BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate            DATETIMEOFFSET     NULL
        ,CreateDate               DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                 VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf         VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate               DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                 VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf         VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT PK_DataConfigurationRuleValue PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_DataConfigurationRuleValue_Id
    ON data.DataConfigurationRuleValue(Id);
GO

CREATE INDEX IX_DataConfigurationRuleValue_IsCurrent
    ON data.DataConfigurationRuleValue(IsCurrent);
GO

CREATE INDEX IX_DataConfigurationRuleValue_IsDeleted
    ON data.DataConfigurationRuleValue(IsDeleted);
GO

CREATE INDEX IX_DataConfigurationRuleValue_DataConfigurationRuleId
    ON data.DataConfigurationRuleValue(DataConfigurationRuleId);
GO

CREATE UNIQUE INDEX UX_DataConfigurationRuleValue_Id_Current
    ON data.DataConfigurationRuleValue(Id)
    WHERE IsCurrent = 1;
GO

-- The order of a rule's current values: two values never share a place.
CREATE UNIQUE INDEX UX_DataConfigurationRuleValue_Rule_Ordinal_Current
    ON data.DataConfigurationRuleValue(DataConfigurationRuleId, Ordinal)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO
