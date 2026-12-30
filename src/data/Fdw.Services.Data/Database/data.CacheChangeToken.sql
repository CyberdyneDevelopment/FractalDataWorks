-- Why: one row per cache invalidation tag ({Path}.{Container}, e.g. conn.Connection), holding the token of the
-- last configuration change any host published for it (FDW-4782). A host that writes configuration sets a new
-- token for each tag it changed; every host with a result cache reads the table now and then and drops a tag
-- whose token is not the one it saw last, so a write in one host reaches the others' caches within one poll.
--
-- Why it breaks the table conventions (no RowId/Id, no IsCurrent/IsDeleted, no audit columns): it is STATE,
-- not versioned configuration. A row is overwritten in place, never versioned, and the only question asked of
-- it is "did the token change". It is keyed on Tag alone.
--
-- Why no DEFAULT: Token is minted by the code (Guid.CreateVersion7) and compared for equality only, so two
-- writes are never ordered; ChangedAt is set by the code too. A database-minted value would have to come back
-- across the connection layer, and would differ between connection types.
--
-- Why no TenantId/VisibilityGroupId and no security policy: a tag names a container, not a tenant's row. Every
-- host reads the whole table under the system context, and a change in one tenant's rows has to drop the cached
-- reads of every caller, so the table stays outside row-level security.
CREATE TABLE data.CacheChangeToken
    (
         Tag                VARCHAR(256)       NOT NULL
        ,Token              UNIQUEIDENTIFIER   NOT NULL
        ,ChangedAt          DATETIMEOFFSET     NOT NULL
        ,CONSTRAINT PK_CacheChangeToken PRIMARY KEY CLUSTERED (Tag)
    );
GO
