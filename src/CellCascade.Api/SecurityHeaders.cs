namespace CellCascade.Api;

/// <summary>The security headers the API sends with every response.</summary>
public static class SecurityHeaders
{
    /// <summary>
    /// Scripts, styles, requests load only from this server. Inline scripts, inline styles, plug-ins, framing by any
    /// site are refused.
    /// </summary>
    public const string ContentSecurityPolicy =
        "default-src 'self'; base-uri 'self'; connect-src 'self'; form-action 'self'; frame-ancestors 'none'; " +
        "img-src 'self' data:; object-src 'none'; script-src 'self'; style-src 'self'";
}
