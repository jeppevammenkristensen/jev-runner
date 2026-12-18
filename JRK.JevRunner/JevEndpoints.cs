using JetBrains.Annotations;

namespace JRK.JevRunner;

/// <summary>
/// Provides the default and US-only base URIs and endpoints for the TypeSafe System One API.
/// </summary>
public class JevEndpoints
{
    /// <summary>
    /// Gets the base URI for the US-only TypeSafe API.
    /// </summary>
    [UsedImplicitly]
    public static Uri UsOnlyDomain => new ("https://api.us.typesafe.ai");

    /// <summary>
    /// The base URI used to construct <see cref="DefaultEndpoint"/>.
    /// </summary>
    [UsedImplicitly]
    public static readonly Uri DefaultDomain = new ("https://api.typesafe.ai");

    /// <summary>
    /// Gets the default System One endpoint.
    /// </summary>
    public static SystemOneEndpoint DefaultEndpoint => GetSystemOneEndpoint(DefaultDomain);

    /// <summary>
    /// Gets the US-only System One endpoint.
    /// </summary>
    [UsedImplicitly]
    public static SystemOneEndpoint UsOnlyEndpoint => GetSystemOneEndpoint(UsOnlyDomain);

    private static SystemOneEndpoint GetSystemOneEndpoint(Uri domain)
    {
        return (SystemOneEndpoint)new Uri(domain, "v1/systemone");
    }
}
