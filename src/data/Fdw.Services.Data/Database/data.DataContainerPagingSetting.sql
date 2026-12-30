CREATE TABLE data.DataContainerPagingSetting
    (
         RowId                INT IDENTITY(1,1) NOT NULL
        ,Id                   UNIQUEIDENTIFIER   NOT NULL
        ,DataContainerRowId   INT   NOT NULL
        -- One setting an HTTP container states for its paging (FDW-5562): the name of a key the container's effective paging style reads
        -- (PagingPageSize, PagingMaxPages, PagingNextLinkPath ... the HttpPagingProperties names), and its value. The same shape as
        -- conn.HttpConnectionProperty, which holds the connection's. A key the container leaves out has no row: it takes the connection's
        -- value, or the style's declared default. Which names are valid for the container's style is the style's to say, checked by the
        -- API when the container is saved, so a new style needs no schema change.
        ,[Name]               VARCHAR(200)      NOT NULL
        ,Value                VARCHAR(4000)     NOT NULL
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
        ,CONSTRAINT FK_DataContainerPagingSetting_DataContainer FOREIGN KEY (DataContainerRowId) REFERENCES data.DataContainer(RowId)
        ,CONSTRAINT PK_DataContainerPagingSetting PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_DataContainerPagingSetting_DataContainerRowId
    ON data.DataContainerPagingSetting(DataContainerRowId);
GO

CREATE INDEX IX_DataContainerPagingSetting_Id
    ON data.DataContainerPagingSetting(Id);
GO

CREATE INDEX IX_DataContainerPagingSetting_IsCurrent
    ON data.DataContainerPagingSetting(IsCurrent);
GO

CREATE INDEX IX_DataContainerPagingSetting_IsDeleted
    ON data.DataContainerPagingSetting(IsDeleted);
GO

CREATE UNIQUE INDEX UX_DataContainerPagingSetting_DataContainerRowId_Name_Current
    ON data.DataContainerPagingSetting(DataContainerRowId, [Name])
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_DataContainerPagingSetting_Id_Current
    ON data.DataContainerPagingSetting(Id)
    WHERE IsCurrent = 1;
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'One paging setting an HTTP container states, overriding its connection''s (FDW-5562).',
    @level0type = N'SCHEMA', @level0name = N'data',
    @level1type = N'TABLE',  @level1name = N'DataContainerPagingSetting';
GO
