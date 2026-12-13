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

    /// <summary>
    /// An Editor or Admin: create and edit Flags, change configs (in production too, as far as the policy
    /// knows: <c>FlagConfigService</c> then refuses an Editor there, and <c>FlagService</c> refuses an Editor
    /// who changes the value of a Variation production uses) and run Health Analysis.
    /// </summary>
    public const string AtLeastEditor = "AtLeastEditor";

    /// <summary>An Admin: create Projects and Environments, and archive Flags.</summary>
    public const string Admin = "Admin";
}
