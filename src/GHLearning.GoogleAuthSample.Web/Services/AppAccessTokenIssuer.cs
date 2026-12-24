namespace GHLearning.GoogleAuthSample.Web.Services;

public static class AppAccessTokenIssuer
{
    public static readonly TimeSpan AccessTokenLifetime = TimeSpan.FromMinutes(15);

    public static (string Token, DateTimeOffset ExpiresAt) Issue(DateTimeOffset now)
    {
        var token = Guid.NewGuid().ToString("N");
        var expiresAt = now.Add(AccessTokenLifetime);
        return (token, expiresAt);
    }
}
