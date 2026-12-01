-- Why: row-level security of the tables this package owns, with the predicates ConfigurationDb states for them (FDW-6919).
CREATE SECURITY POLICY security.UserPolicy
    ADD FILTER PREDICATE security.fn_UserFilter(Id, TenantId) ON usr.Users,
    ADD BLOCK PREDICATE security.fn_UserWriteFilter(Id, TenantId) ON usr.Users AFTER INSERT,
    ADD BLOCK PREDICATE security.fn_UserWriteFilter(Id, TenantId) ON usr.Users AFTER UPDATE,
    ADD BLOCK PREDICATE security.fn_UserWriteFilter(Id, TenantId) ON usr.Users BEFORE UPDATE,
    ADD BLOCK PREDICATE security.fn_UserWriteFilter(Id, TenantId) ON usr.Users BEFORE DELETE,
    ADD FILTER PREDICATE security.fn_UserConfigurationFilter(UsersRowId, TenantId) ON usr.UsersConfiguration,
    ADD BLOCK PREDICATE security.fn_UserConfigurationWriteFilter(UsersRowId, TenantId) ON usr.UsersConfiguration AFTER INSERT,
    ADD BLOCK PREDICATE security.fn_UserConfigurationWriteFilter(UsersRowId, TenantId) ON usr.UsersConfiguration AFTER UPDATE,
    ADD BLOCK PREDICATE security.fn_UserConfigurationWriteFilter(UsersRowId, TenantId) ON usr.UsersConfiguration BEFORE UPDATE,
    ADD BLOCK PREDICATE security.fn_UserConfigurationWriteFilter(UsersRowId, TenantId) ON usr.UsersConfiguration BEFORE DELETE
    WITH (STATE = ON);
GO
