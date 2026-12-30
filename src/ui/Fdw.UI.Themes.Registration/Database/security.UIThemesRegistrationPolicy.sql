-- Why: row-level security of the tables this package owns, with the predicates ConfigurationDb states for them (FDW-6919).
CREATE SECURITY POLICY security.UIThemesRegistrationPolicy
    ADD FILTER PREDICATE security.fn_TenantFilter(TenantId, VisibilityGroupId) ON settings.Theme,
    ADD BLOCK PREDICATE security.fn_TenantWriteFilter(TenantId, VisibilityGroupId) ON settings.Theme AFTER INSERT,
    ADD BLOCK PREDICATE security.fn_TenantWriteFilter(TenantId, VisibilityGroupId) ON settings.Theme AFTER UPDATE,
    ADD BLOCK PREDICATE security.fn_TenantWriteFilter(TenantId, VisibilityGroupId) ON settings.Theme BEFORE UPDATE,
    ADD BLOCK PREDICATE security.fn_TenantWriteFilter(TenantId, VisibilityGroupId) ON settings.Theme BEFORE DELETE,
    ADD FILTER PREDICATE security.fn_TenantFilter(TenantId, VisibilityGroupId) ON settings.ThemeConfiguration,
    ADD BLOCK PREDICATE security.fn_ThemeDefaultWriteFilter(TenantId, VisibilityGroupId, IsDefault) ON settings.ThemeConfiguration AFTER INSERT,
    ADD BLOCK PREDICATE security.fn_ThemeDefaultWriteFilter(TenantId, VisibilityGroupId, IsDefault) ON settings.ThemeConfiguration AFTER UPDATE,
    ADD BLOCK PREDICATE security.fn_ThemeDefaultWriteFilter(TenantId, VisibilityGroupId, IsDefault) ON settings.ThemeConfiguration BEFORE UPDATE,
    ADD BLOCK PREDICATE security.fn_ThemeDefaultWriteFilter(TenantId, VisibilityGroupId, IsDefault) ON settings.ThemeConfiguration BEFORE DELETE
    WITH (STATE = ON);
GO
