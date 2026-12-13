namespace Banderas.Domain.Enums;

/// <summary>
/// The two kinds of SDK Key (ADR-0007). Member names are the wire contract (<c>"Server"</c>, <c>"Client"</c>):
/// don't rename them.
/// </summary>
public enum SdkKeyKind
{
    /// <summary>A secret key for backend applications: <c>bnd_srv_…</c>.</summary>
    Server,

    /// <summary>A key assumed public, shipped to browsers and mobile apps: <c>bnd_cli_…</c>.</summary>
    Client,
}
