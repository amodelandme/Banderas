namespace Banderas.Api.Infrastructure.Auth;

/// <summary>
/// The named authorization policies controllers put on management routes: the role-only rules (ADR-0012).
/// Data-dependent rules, such as only an Admin changing an Environment marked as production, live in the
/// services instead.
/// </summary>
public static class AuthPolicies
{
    /// <summary>A person with any Banderas role: Viewer, Editor or Admin. Every management route needs it.</summary>
    public const string AtLeastViewer = "AtLeastViewer";
}
