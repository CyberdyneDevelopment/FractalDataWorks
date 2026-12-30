-- FDW-8232: rows for the whole server are written only as shared rows (ConfigurationDb).
-- Creates security.fn_SharedWriteFilter and security.fn_ThemeDefaultWriteFilter when they are absent, and points the block predicates of
-- settings.ServerSetting, settings.ServerSettingConfiguration and settings.ThemeConfiguration at them when they do not already. Safe to run more
-- than once. It changes no row: a row already owned by a named tenant stays where it is (FDW-8232-shared-writes.md says how to find one).
-- The policy that holds a table is read from the database, never named here (FDW-8604): ConfigurationDb has all three tables in
-- security.SettingsPolicy, a database built from the packages' SQL has the two server-setting tables in security.SettingsPolicy and
-- settings.ThemeConfiguration in security.UIThemesRegistrationPolicy. A table that is not in the database, or that no policy covers, has nothing to
-- move: it is said and left alone. A database whose predicates are on the two functions already (one built from the new DDL, or a second run) also
-- says "nothing to do".
SET XACT_ABORT ON;
GO

IF OBJECT_ID(N'settings.ServerSetting', N'U') IS NULL AND OBJECT_ID(N'settings.ThemeConfiguration', N'U') IS NULL
BEGIN
    PRINT N'FDW-8232: none of the settings tables is here: nothing to do.';
END
ELSE
BEGIN
    DECLARE @changed INT = 0;

    IF OBJECT_ID(N'security.fn_SharedWriteFilter', N'IF') IS NULL
    BEGIN
        EXEC(N'CREATE FUNCTION security.fn_SharedWriteFilter(
    @TenantId            UNIQUEIDENTIFIER
    ,@VisibilityGroupId  UNIQUEIDENTIFIER
)
RETURNS TABLE
WITH SCHEMABINDING
AS
RETURN SELECT 1 AS fn_result
WHERE
    @TenantId IN (N''FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF'', N''EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'')
    AND EXISTS (SELECT 1 FROM security.fn_TenantWriteFilter(@TenantId, @VisibilityGroupId));');
        SET @changed += 1;
    END;

    IF OBJECT_ID(N'security.fn_ThemeDefaultWriteFilter', N'IF') IS NULL
    BEGIN
        EXEC(N'CREATE FUNCTION security.fn_ThemeDefaultWriteFilter(
    @TenantId            UNIQUEIDENTIFIER
    ,@VisibilityGroupId  UNIQUEIDENTIFIER
    ,@IsDefault          BIT
)
RETURNS TABLE
WITH SCHEMABINDING
AS
RETURN SELECT 1 AS fn_result
WHERE
    (@IsDefault = 0 OR @TenantId IN (N''FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF'', N''EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE''))
    AND EXISTS (SELECT 1 FROM security.fn_TenantWriteFilter(@TenantId, @VisibilityGroupId));');
        SET @changed += 1;
    END;

    -- One table's four block predicates move to a function, unless they are on it already.
    DECLARE @moves TABLE (TableName SYSNAME, Predicate NVARCHAR(400));
    INSERT INTO @moves VALUES
        (N'settings.ServerSetting', N'security.fn_SharedWriteFilter(TenantId, VisibilityGroupId)'),
        (N'settings.ServerSettingConfiguration', N'security.fn_SharedWriteFilter(TenantId, VisibilityGroupId)'),
        (N'settings.ThemeConfiguration', N'security.fn_ThemeDefaultWriteFilter(TenantId, VisibilityGroupId, IsDefault)');

    DECLARE @table SYSNAME, @predicate NVARCHAR(400), @function SYSNAME, @policy NVARCHAR(300), @sql NVARCHAR(MAX);
    DECLARE moves CURSOR LOCAL FAST_FORWARD FOR SELECT TableName, Predicate FROM @moves;
    OPEN moves;
    FETCH NEXT FROM moves INTO @table, @predicate;
    WHILE @@FETCH_STATUS = 0
    BEGIN
        SET @function = LEFT(@predicate, CHARINDEX(N'(', @predicate) - 1);
        -- The policy that holds the table's block predicates (none when the table is absent or no policy covers it).
        SET @policy = (
            SELECT TOP (1) QUOTENAME(SCHEMA_NAME(p.schema_id)) + N'.' + QUOTENAME(p.name)
            FROM sys.security_predicates sp
            JOIN sys.security_policies p ON p.object_id = sp.object_id
            WHERE sp.target_object_id = OBJECT_ID(@table) AND sp.predicate_type_desc = N'BLOCK'
            ORDER BY p.name);
        IF @policy IS NULL
            PRINT N'FDW-8232: ' + @table + N' is not covered by a security policy here: left alone.';
        ELSE IF EXISTS (
            SELECT 1 FROM sys.security_predicates sp
            WHERE sp.target_object_id = OBJECT_ID(@table) AND sp.predicate_type_desc = N'BLOCK'
              AND sp.predicate_definition NOT LIKE N'%' + PARSENAME(@function, 1) + N'%')
        BEGIN
            SET @sql = N'ALTER SECURITY POLICY ' + @policy
                + N' ALTER BLOCK PREDICATE ' + @predicate + N' ON ' + @table + N' AFTER INSERT,'
                + N' ALTER BLOCK PREDICATE ' + @predicate + N' ON ' + @table + N' AFTER UPDATE,'
                + N' ALTER BLOCK PREDICATE ' + @predicate + N' ON ' + @table + N' BEFORE UPDATE,'
                + N' ALTER BLOCK PREDICATE ' + @predicate + N' ON ' + @table + N' BEFORE DELETE;';
            EXEC (@sql);
            SET @changed += 1;
        END;
        FETCH NEXT FROM moves INTO @table, @predicate;
    END;
    CLOSE moves;
    DEALLOCATE moves;

    IF @changed = 0
        PRINT N'FDW-8232: the block predicates are on fn_SharedWriteFilter and fn_ThemeDefaultWriteFilter already: nothing to do.';
END;
GO

-- What the run left: 4 block predicates on each table naming its function (0, 0, 0 on a database with no settings policy).
SELECT
    (SELECT COUNT(1) FROM sys.security_predicates WHERE target_object_id = OBJECT_ID(N'settings.ServerSetting')
        AND predicate_type_desc = N'BLOCK' AND predicate_definition LIKE N'%fn_SharedWriteFilter%') AS ServerSettingShared,
    (SELECT COUNT(1) FROM sys.security_predicates WHERE target_object_id = OBJECT_ID(N'settings.ServerSettingConfiguration')
        AND predicate_type_desc = N'BLOCK' AND predicate_definition LIKE N'%fn_SharedWriteFilter%') AS ServerSettingConfigurationShared,
    (SELECT COUNT(1) FROM sys.security_predicates WHERE target_object_id = OBJECT_ID(N'settings.ThemeConfiguration')
        AND predicate_type_desc = N'BLOCK' AND predicate_definition LIKE N'%fn_ThemeDefaultWriteFilter%') AS ThemeConfigurationDefault;
GO
