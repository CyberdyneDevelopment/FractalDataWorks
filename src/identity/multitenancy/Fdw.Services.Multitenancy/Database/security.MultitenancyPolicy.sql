-- Why: row-level security of the tables this package owns, with the predicates ConfigurationDb states for them (FDW-6919).
CREATE SECURITY POLICY security.MultitenancyPolicy
    ADD FILTER PREDICATE security.fn_TenantFilter(TenantId, VisibilityGroupId) ON settings.Multitenancy,
    ADD BLOCK PREDICATE security.fn_TenantWriteFilter(TenantId, VisibilityGroupId) ON settings.Multitenancy AFTER INSERT,
    ADD BLOCK PREDICATE security.fn_TenantWriteFilter(TenantId, VisibilityGroupId) ON settings.Multitenancy AFTER UPDATE,
    ADD BLOCK PREDICATE security.fn_TenantWriteFilter(TenantId, VisibilityGroupId) ON settings.Multitenancy BEFORE UPDATE,
    ADD BLOCK PREDICATE security.fn_TenantWriteFilter(TenantId, VisibilityGroupId) ON settings.Multitenancy BEFORE DELETE
    WITH (STATE = ON);
GO
