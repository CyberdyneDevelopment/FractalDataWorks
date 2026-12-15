CREATE TABLE rsl.PollyRetryResiliency
    (
         RowId                    INT IDENTITY(1,1) NOT NULL
        ,Id                       UNIQUEIDENTIFIER   NOT NULL
        ,ResiliencyPolicyRowId    INT   NOT NULL
        ,MaxRetries               INT                NOT NULL
        -- Why: BackoffKind values are Exponential, Fixed, Random — resolved via application layer.
        ,BackoffKind              VARCHAR(50)       NOT NULL
        ,BaseDelayMs              INT                NOT NULL
        ,MaxDelayMs               INT                NOT NULL
        ,JitterPercent            INT                NULL
        ,CircuitBreakerThreshold  INT                NULL
        ,TimeoutSeconds           INT                NULL
        ,IsCurrent                BIT                NOT NULL DEFAULT 1
        ,IsDeleted                BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate            DATETIMEOFFSET     NULL
        ,CreateDate               DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                 VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf         VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate               DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                 VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf         VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_PollyRetryResiliency_ResiliencyPolicy FOREIGN KEY (ResiliencyPolicyRowId) REFERENCES rsl.ResiliencyPolicy(RowId)
        ,CONSTRAINT PK_PollyRetryResiliency PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_PollyRetryResiliency_Id
    ON rsl.PollyRetryResiliency(Id);
GO

CREATE INDEX IX_PollyRetryResiliency_ResiliencyPolicyRowId
    ON rsl.PollyRetryResiliency(ResiliencyPolicyRowId);
GO

CREATE INDEX IX_PollyRetryResiliency_IsCurrent
    ON rsl.PollyRetryResiliency(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE UNIQUE INDEX UX_PollyRetryResiliency_Id_Current
    ON rsl.PollyRetryResiliency(Id)
    WHERE IsCurrent = 1;
GO
