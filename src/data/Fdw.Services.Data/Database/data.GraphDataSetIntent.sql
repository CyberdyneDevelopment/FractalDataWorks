-- The intended sources of a Graph data set (FDW-5294): what an abstract data set says it will read before any detail is known.
-- An intent is a line from a data store, or from another data set, to this data set, with no container, mapping or filter chosen.
-- It is part of the definition: it is saved, versioned and read back with the Graph data set, shown in lineage marked intended, and
-- reported by the check as "not bound yet", never as a problem that blocks a save. Binding the data set replaces the intents (the
-- save that binds carries none); the data set is not recreated. An intent never makes a data set readable and never feeds a field out.
-- Owned by one data.GraphDataSetConfiguration row through GraphDataSetConfigurationRowId, as data.GraphDataSetField is.
-- No foreign key to a data store or a data set: a data store can be external and not registered, and an abstract data set can
-- point at another that is abstract too. The names are checked by the story 2 check, which reports them.
CREATE TABLE data.GraphDataSetIntent
    (
         RowId              INT IDENTITY(1,1) NOT NULL
        ,Id                 UNIQUEIDENTIFIER   NOT NULL
        ,GraphDataSetConfigurationRowId  INT   NOT NULL
        -- The name of a GraphIntentKinds option (DataStore, DataSet). The list is a TypeCollection, so there is no CHECK over the names.
        ,IntentKind         VARCHAR(50)       NOT NULL
        -- A DataStore intent names the store it reads from; the store can be external.
        ,DataStoreName      VARCHAR(200)      NULL
        -- A DataSet intent cites the logical Id and the name of the data set it reads from. The name is kept so an intent still reads
        -- when the data set it names is not visible to the reader.
        ,SourceDataSetId    UNIQUEIDENTIFIER   NULL
        ,SourceDataSetName  VARCHAR(200)      NULL
        ,Note               VARCHAR(MAX)      NULL
        ,Ordinal            INT                NOT NULL
        ,TenantId           UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId  UNIQUEIDENTIFIER   NULL
        ,IsCurrent          BIT                NOT NULL DEFAULT 1
        ,IsDeleted          BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate      DATETIMEOFFSET     NULL
        ,CreateDate         DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy           VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf   VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate         DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy           VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf   VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        -- Who stated the intention and when (FDW-5452): their own columns, for the reason the note's are (the audit columns hold the SQL login and reset when a child row is
        -- inserted fresh). Null only for an intention stated before authors were recorded; the server sets both on every new one. Last, so an existing database that takes
        -- them with ALTER TABLE ADD has the columns in the order this file declares.
        ,AuthorUserId       UNIQUEIDENTIFIER   NULL
        ,AuthoredAt         DATETIMEOFFSET     NULL
        ,CONSTRAINT FK_GraphDataSetIntent_GraphDataSetConfiguration FOREIGN KEY (GraphDataSetConfigurationRowId) REFERENCES data.GraphDataSetConfiguration(RowId)
        -- Written so that a kind added to the collection later stays open: each CHECK binds only the kind it names.
        ,CONSTRAINT CK_GraphDataSetIntent_DataStore CHECK (IntentKind <> 'DataStore' OR (DataStoreName IS NOT NULL AND SourceDataSetId IS NULL AND SourceDataSetName IS NULL))
        ,CONSTRAINT CK_GraphDataSetIntent_DataSet CHECK (IntentKind <> 'DataSet' OR (SourceDataSetId IS NOT NULL AND SourceDataSetName IS NOT NULL AND DataStoreName IS NULL))
        ,CONSTRAINT CK_GraphDataSetIntent_Author CHECK ((AuthorUserId IS NULL AND AuthoredAt IS NULL) OR (AuthorUserId IS NOT NULL AND AuthoredAt IS NOT NULL))
        ,CONSTRAINT PK_GraphDataSetIntent PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_GraphDataSetIntent_Id
    ON data.GraphDataSetIntent(Id);
GO

CREATE INDEX IX_GraphDataSetIntent_GraphDataSetConfigurationRowId
    ON data.GraphDataSetIntent(GraphDataSetConfigurationRowId);
GO

CREATE INDEX IX_GraphDataSetIntent_IsCurrent
    ON data.GraphDataSetIntent(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_GraphDataSetIntent_IsDeleted
    ON data.GraphDataSetIntent(IsDeleted);
GO

CREATE UNIQUE INDEX UX_GraphDataSetIntent_Id_Current
    ON data.GraphDataSetIntent(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

-- A data set states each intended source once.
CREATE UNIQUE INDEX UX_GraphDataSetIntent_Config_Source_Current
    ON data.GraphDataSetIntent(GraphDataSetConfigurationRowId, IntentKind, DataStoreName, SourceDataSetId)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The intended sources of a Graph data set: what an abstract data set says it will read before details are known (FDW-5294).',
    @level0type = N'SCHEMA', @level0name = N'data',
    @level1type = N'TABLE',  @level1name = N'GraphDataSetIntent';
GO
