namespace Banderas.Api.Shared;

/// <summary>
/// The person making a management request, built from their JWT (ADR-0012). Controllers pass it to every
/// mutating service method, so a service can apply data-dependent rules (the production rule) and record who
/// made a change (the audit log) without depending on <c>HttpContext</c>.
/// </summary>
/// <param name="UserId">The stable ID from the configured user ID claim (<c>sub</c>; Entra: <c>oid</c>).</param>
/// <param name="Name">The display name at the time of the request, from <c>name</c>; the user ID if absent.</param>
/// <param name="Role">The highest role the token carries.</param>
public sealed record Caller(string UserId, string Name, Role Role);

/// <summary>
/// A person's role, which applies in every Project (ADR-0011). Declared from least to most privileged, so
/// <c>caller.Role &gt;= Role.Editor</c> reads as "at least Editor".
/// </summary>
public enum Role
{
    Viewer,
    Editor,
    Admin,
}
