-- The fields out of a Graph data set (FDW-5286): what a reader of the data set sees. A Graph field out is fed by a component
-- output, named in FedByComponent and FedByField, and an abstract data set's fields have neither. It has its own table because data.DataSetField's owner check
-- admits exactly the three older kinds and an existing table does not change.
CREATE TABLE data.GraphDataSetField
    (
         RowId              INT IDENTITY(1,1) NOT NULL
        ,Id                 UNIQUEIDENTIFIER   NOT NULL
        ,GraphDataSetConfigurationRowId  INT   NOT NULL
        ,[Name]             VARCHAR(200)      NOT NULL
        -- Why nullable: a sketched field can be named before anyone has decided its type.
        ,TypeName           VARCHAR(50)       NULL
        ,[Role]             VARCHAR(50)       NULL
        ,IsNullable         BIT                NOT NULL
        ,IsRequired         BIT                NOT NULL
        ,IsSystemProvided   BIT                NOT NULL
        ,MaxLength          INT                NULL
        ,Ordinal            INT                NOT NULL
        ,IsKey              BIT                NOT NULL
        ,IsIndexed          BIT                NOT NULL
        ,IsJoinKey          BIT                NOT NULL
        ,CalculationName    VARCHAR(200)      NULL
        -- The component and its output field that feed this field out. Both NULL while the data set is abstract; the check
        -- reports it as not bound yet, and a graph that has components refuses a field out that nothing feeds.
        ,FedByComponent     VARCHAR(200)      NULL
        ,FedByField         VARCHAR(200)      NULL
        -- 470168002 is NotYetClassified: the level everything carries until someone classifies it. Never NULL.
        ,ClassificationId   INT                NOT NULL
        -- 1336224043 is NotYetTyped (Fdw.Schema.NotYetTypedDatumType): the datum type every column carries until someone says
        -- what its data is (FDW-988). Never NULL.
        ,DatumTypeId        INT                NOT NULL
        -- No default (FDW-1102): whoever creates a field says whether callers may filter on it.
        ,IsFilterable       BIT                NOT NULL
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
        ,CONSTRAINT FK_GraphDataSetField_GraphDataSetConfiguration FOREIGN KEY (GraphDataSetConfigurationRowId) REFERENCES data.GraphDataSetConfiguration(RowId)
        ,CONSTRAINT CK_GraphDataSetField_FedBy CHECK ((FedByComponent IS NULL AND FedByField IS NULL) OR (FedByComponent IS NOT NULL AND FedByField IS NOT NULL))
        ,CONSTRAINT PK_GraphDataSetField PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_GraphDataSetField_Id
    ON data.GraphDataSetField(Id);
GO

CREATE INDEX IX_GraphDataSetField_GraphDataSetConfigurationRowId
    ON data.GraphDataSetField(GraphDataSetConfigurationRowId);
GO

CREATE INDEX IX_GraphDataSetField_IsCurrent
    ON data.GraphDataSetField(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_GraphDataSetField_IsDeleted
    ON data.GraphDataSetField(IsDeleted);
GO

CREATE UNIQUE INDEX UX_GraphDataSetField_Id_Current
    ON data.GraphDataSetField(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_GraphDataSetField_Config_Name_Current
    ON data.GraphDataSetField(GraphDataSetConfigurationRowId, [Name])
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The fields out of a Graph data set (FDW-5286).',
    @level0type = N'SCHEMA', @level0name = N'data',
    @level1type = N'TABLE',  @level1name = N'GraphDataSetField';
GO
