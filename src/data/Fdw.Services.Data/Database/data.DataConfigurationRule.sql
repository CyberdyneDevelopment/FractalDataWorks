-- FDW-6332 (FDW-6339): a data configuration rule. A rule records WHICH values were picked from one column of one data container; it
-- knows nothing about how they are used. What a consumer does with them (a filter on a data command, an IN list in a SQL script, a
-- string match) is the consumer's decision, so nothing here names a command, a connection kind or a way to combine rules.
-- The basis (DataStore, DataPath, Container, [Column]) names the container column the values were picked from; it also tells a screen
-- which column to list the candidate values of. It is fixed once the rule is saved; a rule for another container is made again there.
-- Path names the kind of selection (In, Equals, NotIn, ...) from its own type collection, one name per level; it is validated against
-- that collection by the service, never here, so there is no CHECK and no limit on its depth (1000 is a width, not a rule).
-- Owner: OwnerKind names what owns the rule (an organization or a workspace) and OwnerId which one; an organization rule also sets
-- VisibilityGroupId so row-level security shows it only to that organization, and a workspace rule has a workspace.WorkspaceResource
-- row (Relationship Owns). The custodian (a user) sets the rule up and, with RequiredPermission when it is stated, decides who may change it.
-- Versioning is as for every configuration table: a change closes the current row (IsCurrent = 0) and inserts a new current row under the
-- same Id; a remove marks the row IsDeleted and leaves it current. There is no Version column; CreateDate and ModifyDate say when.
-- Why no DEFAULT on Id: the application mints it (Guid.CreateVersion7); a database default makes the insert drop the application's value.
-- Why no DEFAULT on Active: a person states whether the rule is on; nothing guesses it.
CREATE TABLE data.DataConfigurationRule
    (
         RowId                INT IDENTITY(1,1) NOT NULL
        ,Id                   UNIQUEIDENTIFIER   NOT NULL
        ,[Name]               VARCHAR(200)      NOT NULL
        ,Abbreviation         VARCHAR(20)       NOT NULL
        ,DataStore            VARCHAR(100)      NOT NULL
        ,DataPath             VARCHAR(200)      NOT NULL
        ,Container            VARCHAR(200)      NOT NULL
        ,[Column]             VARCHAR(200)      NOT NULL
        ,[Path]               VARCHAR(1000)     NOT NULL
        ,OwnerKind            VARCHAR(20)       NOT NULL
        ,OwnerId              UNIQUEIDENTIFIER   NOT NULL
        ,CustodianUserId      UNIQUEIDENTIFIER   NOT NULL
        ,RequiredPermission   VARCHAR(256)      NULL
        ,Active               BIT                NOT NULL
        ,TenantId             UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId    UNIQUEIDENTIFIER   NULL
        ,IsCurrent            BIT                NOT NULL DEFAULT 1
        ,IsDeleted            BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate        DATETIMEOFFSET     NULL
        ,CreateDate           DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy             VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf     VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate           DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy             VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf     VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT PK_DataConfigurationRule PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_DataConfigurationRule_Id
    ON data.DataConfigurationRule(Id);
GO

CREATE INDEX IX_DataConfigurationRule_IsCurrent
    ON data.DataConfigurationRule(IsCurrent);
GO

CREATE INDEX IX_DataConfigurationRule_IsDeleted
    ON data.DataConfigurationRule(IsDeleted);
GO

-- The rules of one container column, as the rules list reads them.
CREATE INDEX IX_DataConfigurationRule_Basis
    ON data.DataConfigurationRule(DataStore, DataPath, Container, [Column]);
GO

CREATE UNIQUE INDEX UX_DataConfigurationRule_Id_Current
    ON data.DataConfigurationRule(Id)
    WHERE IsCurrent = 1;
GO

-- A removed rule stays current (IsDeleted = 1), and its name and abbreviation are free to reuse.
CREATE UNIQUE INDEX UX_DataConfigurationRule_Basis_Name_Current
    ON data.DataConfigurationRule(DataStore, DataPath, Container, [Column], [Name])
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_DataConfigurationRule_Basis_Abbreviation_Current
    ON data.DataConfigurationRule(DataStore, DataPath, Container, [Column], Abbreviation)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO
