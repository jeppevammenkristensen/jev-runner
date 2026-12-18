namespace JRK.JevRunner;

public sealed record SystemOneEndpoint(Uri Uri)
{
    public static explicit operator SystemOneEndpoint(Uri uri) => new SystemOneEndpoint(uri);
    
    public static implicit operator Uri(SystemOneEndpoint endpoint) => endpoint.Uri;

    public override string ToString()
    {
        return Uri.ToString();
    }
}