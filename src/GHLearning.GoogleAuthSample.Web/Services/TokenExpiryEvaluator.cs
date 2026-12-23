namespace GHLearning.GoogleAuthSample.Web.Services;

public static class TokenExpiryEvaluator
{
    public static bool ShouldRefresh(DateTimeOffset? expiresAt, DateTimeOffset now, TimeSpan threshold)
    {
        if (expiresAt is null)
        {
            return false;
        }

        return expiresAt.Value - now < threshold;
    }
}
