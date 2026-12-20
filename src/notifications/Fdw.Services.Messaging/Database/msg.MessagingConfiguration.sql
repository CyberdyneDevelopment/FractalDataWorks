-- The Messaging implementation: where this deployment keeps its messages. Reached only through
-- its domain row -- MessagingRowId is the foreign key to the domain row; the implementation carries no Id of its own.
CREATE TABLE msg.MessagingConfiguration
    (
         RowId                 INT IDENTITY(1,1) NOT NULL
        ,MessagingRowId        INT                NOT NULL
        ,DataStoreName         VARCHAR(100)      NULL
        ,PathName              VARCHAR(100)      NULL
        ,TenantId              UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId     UNIQUEIDENTIFIER   NULL
        ,IsCurrent             BIT                NOT NULL DEFAULT 1
        ,IsDeleted             BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate         DATETIMEOFFSET     NULL
        ,CreateDate            DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy              VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf      VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate            DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy              VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf      VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_MessagingConfiguration_Messaging FOREIGN KEY (MessagingRowId) REFERENCES msg.Messaging(RowId)
        ,CONSTRAINT PK_MessagingConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_MessagingConfiguration_IsCurrent
    ON msg.MessagingConfiguration(IsCurrent);
GO

CREATE INDEX IX_MessagingConfiguration_IsDeleted
    ON msg.MessagingConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_MessagingConfiguration_MessagingRowId_Current
    ON msg.MessagingConfiguration(MessagingRowId)
    WHERE IsCurrent = 1;
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by MessagingRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_MessagingConfiguration_MessagingRowId
    ON msg.MessagingConfiguration(MessagingRowId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The Messaging implementation -- the store and path this deployment keeps its messages in.',
    @level0type = N'SCHEMA', @level0name = N'msg',
    @level1type = N'TABLE',  @level1name = N'MessagingConfiguration';
GO
