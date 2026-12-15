CREATE TABLE data.DataSetField
    (
         RowId              INT IDENTITY(1,1) NOT NULL
        ,Id                 UNIQUEIDENTIFIER   NOT NULL
        ,SimpleDataSetConfigurationRowId  INT  NULL
        ,CompoundDataSetConfigurationRowId  INT  NULL
        ,FederatedDataSetConfigurationRowId  INT  NULL
        ,[Name]             VARCHAR(200)      NOT NULL
        -- Why nullable: a sketched field can be named before anyone has decided its type. The map
        -- draws that state ("no type yet") and it cannot be represented if this is NOT NULL.
        ,TypeName           VARCHAR(50)       NULL
        ,[Role]             VARCHAR(50)       NULL
        ,IsNullable         BIT                NOT NULL
        ,IsRequired         BIT                NOT NULL
        ,IsSystemProvided   BIT                NOT NULL
        ,MaxLength          INT                NULL
        ,Ordinal            INT                NOT NULL
        ,IsKey              BIT                NOT NULL
        ,IsIndexed          BIT                NOT NULL
        ,DefaultValue       VARCHAR(MAX)      NULL
        ,IsJoinKey          BIT                NOT NULL
        ,CalculationName    VARCHAR(200)      NULL
        -- Why this single nullable FK is the whole binding model: a field is bound if and only if
        -- it points at a container field. Solid-versus-dashed at every zoom level reads off this
        -- one column, so there is no second flag to disagree with it.
        ,BoundContainerFieldId    UNIQUEIDENTIFIER   NULL
        ,BindingKind              VARCHAR(50)       NULL
        -- Why keep the score: a re-run of auto-match can show what moved rather than only what is.
        ,BindingConfidence        TINYINT            NULL
        -- 470168002 is NotYetClassified (Fdw.Data.Abstractions.NotYetClassifiedDataClassificationOption):
        -- the level everything carries until someone classifies it. Never NULL.
        ,ClassificationId   INT                NOT NULL
        -- 1336224043 is NotYetTyped (Fdw.Schema.NotYetTypedDatumType): the datum type every column
        -- carries until someone says what its data is (FDW-988). Never NULL.
        ,DatumTypeId        INT                NOT NULL
        -- No default (FDW-1102): whoever creates a field says whether callers may filter on it. When it is 1 the field
        -- takes the operators its datum type and data type allow, and a field still NotYetTyped takes none.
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
        ,CONSTRAINT FK_DataSetField_SimpleDataSetConfiguration FOREIGN KEY (SimpleDataSetConfigurationRowId) REFERENCES data.SimpleDataSetConfiguration(RowId)
        ,CONSTRAINT FK_DataSetField_CompoundDataSetConfiguration FOREIGN KEY (CompoundDataSetConfigurationRowId) REFERENCES data.CompoundDataSetConfiguration(RowId)
        ,CONSTRAINT FK_DataSetField_FederatedDataSetConfiguration FOREIGN KEY (FederatedDataSetConfigurationRowId) REFERENCES data.FederatedDataSetConfiguration(RowId)
        ,CONSTRAINT CK_DataSetField_Owner CHECK ((CASE WHEN SimpleDataSetConfigurationRowId IS NULL THEN 0 ELSE 1 END + CASE WHEN CompoundDataSetConfigurationRowId IS NULL THEN 0 ELSE 1 END + CASE WHEN FederatedDataSetConfigurationRowId IS NULL THEN 0 ELSE 1 END) = 1)
        ,CONSTRAINT PK_DataSetField PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by SimpleDataSetConfigurationRowId under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_DataSetField_SimpleDataSetConfigurationRowId
    ON data.DataSetField(SimpleDataSetConfigurationRowId);
GO

-- FDW-9487: the configuration providers read this table by CompoundDataSetConfigurationRowId under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_DataSetField_CompoundDataSetConfigurationRowId
    ON data.DataSetField(CompoundDataSetConfigurationRowId);
GO

-- FDW-9487: the configuration providers read this table by FederatedDataSetConfigurationRowId under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_DataSetField_FederatedDataSetConfigurationRowId
    ON data.DataSetField(FederatedDataSetConfigurationRowId);
GO

CREATE INDEX IX_DataSetField_Id
    ON data.DataSetField(Id);
GO

CREATE INDEX IX_DataSetField_DataSetId_Simple
    ON data.DataSetField(SimpleDataSetConfigurationRowId)
    WHERE SimpleDataSetConfigurationRowId IS NOT NULL;
GO
CREATE INDEX IX_DataSetField_DataSetId_Compound
    ON data.DataSetField(CompoundDataSetConfigurationRowId)
    WHERE CompoundDataSetConfigurationRowId IS NOT NULL;
GO
CREATE INDEX IX_DataSetField_DataSetId_Federated
    ON data.DataSetField(FederatedDataSetConfigurationRowId)
    WHERE FederatedDataSetConfigurationRowId IS NOT NULL;
GO

CREATE INDEX IX_DataSetField_IsCurrent
    ON data.DataSetField(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_DataSetField_IsDeleted
    ON data.DataSetField(IsDeleted);
GO

CREATE UNIQUE INDEX UX_DataSetField_Id_Current
    ON data.DataSetField(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

-- Why: BindingKind records HOW a field was bound, because a cast or a value map is a different
-- claim from a direct match and the bind screen has to show which one it made.
ALTER TABLE data.DataSetField
    ADD CONSTRAINT CK_DataSetField_BindingKind
    CHECK (BindingKind IS NULL OR BindingKind IN ('Direct', 'Cast', 'ValueMap', 'Adopted'));
GO

CREATE INDEX IX_DataSetField_BoundContainerFieldId
    ON data.DataSetField(BoundContainerFieldId)
    WHERE BoundContainerFieldId IS NOT NULL;
GO
