-- A child of data.GraphDataSetComponent (FDW-6133), the shape of pipe.PipelineComponentSetting for a Graph data set's component: one declared setting no column holds, as invariant text.
CREATE TABLE data.GraphDataSetComponentSetting
    (
         RowId                                 INT IDENTITY(1,1)     NOT NULL
        ,Id                                    UNIQUEIDENTIFIER      NOT NULL
        ,GraphDataSetComponentRowId             INT                    NOT NULL
        ,SettingName                            VARCHAR(100)           NOT NULL
        ,ValueText                              VARCHAR(4000)          NOT NULL
        ,TenantId                              UNIQUEIDENTIFIER      NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId                     UNIQUEIDENTIFIER      NULL
        ,IsCurrent                             BIT                   NOT NULL DEFAULT 1
        ,IsDeleted                             BIT                   NOT NULL DEFAULT 0
        ,SrcCreateDate                         DATETIMEOFFSET        NULL
        ,CreateDate                            DATETIMEOFFSET        NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                              VARCHAR(128)          NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf                      VARCHAR(128)          NOT NULL DEFAULT (suser_sname())
        ,ModifyDate                            DATETIMEOFFSET        NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                              VARCHAR(128)          NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf                      VARCHAR(128)          NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_GraphDataSetComponentSetting_GraphDataSetComponent FOREIGN KEY (GraphDataSetComponentRowId) REFERENCES data.GraphDataSetComponent(RowId)
        ,CONSTRAINT PK_GraphDataSetComponentSetting PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_GraphDataSetComponentSetting_Id
    ON data.GraphDataSetComponentSetting(Id);
GO

CREATE INDEX IX_GraphDataSetComponentSetting_IsCurrent
    ON data.GraphDataSetComponentSetting(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_GraphDataSetComponentSetting_IsDeleted
    ON data.GraphDataSetComponentSetting(IsDeleted);
GO

CREATE INDEX IX_GraphDataSetComponentSetting_GraphDataSetComponentRowId
    ON data.GraphDataSetComponentSetting(GraphDataSetComponentRowId);
GO

CREATE UNIQUE INDEX UX_GraphDataSetComponentSetting_Id_Current
    ON data.GraphDataSetComponentSetting(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_GraphDataSetComponentSetting_GraphDataSetComponentRowId_SettingName_Current
    ON data.GraphDataSetComponentSetting(GraphDataSetComponentRowId, SettingName)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_GraphDataSetComponentSetting_TenantId
    ON data.GraphDataSetComponentSetting(TenantId);
GO

EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'One declared setting of a Graph data set component that no column of the component holds (FDW-6133).', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'GraphDataSetComponentSetting';
GO
