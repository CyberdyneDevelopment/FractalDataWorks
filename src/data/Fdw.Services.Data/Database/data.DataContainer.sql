-- data.DataContainer: its description is not a column here (FDW-6589). It is a row of catalog.Description under the description type DataContainer, owned by the data store,
-- in the language of the caller's tenant; the data store provider writes it on the store's save and fills it on every read that composes it.
CREATE TABLE data.DataContainer
    (
         RowId                INT IDENTITY(1,1) NOT NULL
        ,Id                   UNIQUEIDENTIFIER   NOT NULL
        ,DataPathRowId        INT   NOT NULL
        ,[Name]               VARCHAR(200)      NOT NULL
        ,TypeId               VARCHAR(50)       NOT NULL DEFAULT 'Table'
        ,SourceDescription    VARCHAR(MAX)      NULL
        ,RequiredPermission   VARCHAR(256)      NULL
        ,Format               VARCHAR(50)       NULL
        ,RecordSelector       VARCHAR(500)      NULL
        ,FlattenNestedObjects BIT                NULL
        ,FlattenSeparator     VARCHAR(10)       NULL
        -- File containers (Delimited, Xlsx): what the reader needs to know about the file. NULL means not stated: the reader
        -- then reads the first row as data, and a workbook of several worksheets is refused until SheetName names one.
        ,HasHeader            BIT                NULL
        ,Separator            VARCHAR(10)       NULL
        ,SheetName            VARCHAR(31)       NULL
        -- The format choices a reader or writer of the container makes (FDW-3823). NULL means not stated: a reader or writer whose
        -- format needs one refuses the container, naming it. Nothing is defaulted, and a choice is refused on a format that does not take it.
        ,ContinueOnError             BIT               NULL
        ,PropertyNameCaseInsensitive BIT               NULL
        ,SkipValidation              BIT               NULL
        ,UseElementContent           BIT               NULL
        ,IncludeAttributes           BIT               NULL
        ,RootElementName             VARCHAR(128)      NULL
        ,RowElementName              VARCHAR(128)      NULL
        ,OmitXmlDeclaration          BIT               NULL
        ,ContainsQuotedFields        BIT               NULL
        ,Trim                        BIT               NULL
        ,QuoteChar                   CHAR(1)           NULL
        ,WriteByteOrderMark          BIT               NULL
        ,NeutralizeFormulas          BIT               NULL
        -- A container that is the destination of an HTTP connection: where the rows are sent (a path after the connection's
        -- address), with which method (POST or PUT) and as which content type. NULL means not stated: a destination that
        -- needs one fails naming it when it runs; nothing is defaulted.
        ,WriteEndpoint        VARCHAR(500)      NULL
        ,WriteMethod          VARCHAR(10)       NULL
        ,WriteContentType     VARCHAR(100)      NULL
        -- 470168002 is NotYetClassified (Fdw.Data.Abstractions.NotYetClassifiedDataClassificationOption):
        -- the level everything carries until someone classifies it. Never NULL.
        ,ClassificationId      INT                NOT NULL DEFAULT (470168002)
        ,TenantId              UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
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
        -- Declared last so a database upgraded with scripts/migrations/FDW-5562.sql (ALTER TABLE ADD appends) has the same column order as one built from this file;
        -- a column in the middle would make the next dacpac publish rebuild this table, which is under tenant row-level security (as FDW-5345 and FDW-5452 found).
        -- How an HTTP container pages its rows when it pages differently from its connection (FDW-5562): the name of an HttpPagingStyles
        -- option. NULL means the container takes the connection's style. Its settings are the rows of data.DataContainerPagingSetting.
        ,PagingStyle          VARCHAR(50)       NULL
        ,CONSTRAINT FK_DataContainer_DataPath FOREIGN KEY (DataPathRowId) REFERENCES data.DataPath(RowId)
        ,CONSTRAINT PK_DataContainer PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_DataContainer_DataPathRowId
    ON data.DataContainer(DataPathRowId);
GO

CREATE INDEX IX_DataContainer_Id
    ON data.DataContainer(Id);
GO

CREATE INDEX IX_DataContainer_IsCurrent
    ON data.DataContainer(IsCurrent);
GO

CREATE INDEX IX_DataContainer_IsDeleted
    ON data.DataContainer(IsDeleted);
GO

CREATE UNIQUE INDEX UX_DataContainer_DataPathId_Name_Current
    ON data.DataContainer(DataPathRowId, [Name])
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_DataContainer_Id_Current
    ON data.DataContainer(Id)
    WHERE IsCurrent = 1;
GO
