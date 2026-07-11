namespace EasyGoogleAuth.Web.Services;

public sealed class GoogleTokenRefreshResult
{
    public bool IsSuccess { get; }
    public string? AccessToken { get; }
    public int ExpiresInSeconds { get; }
    public string? Error { get; }

    private GoogleTokenRefreshResult(bool isSuccess, string? accessToken, int expiresInSeconds, string? error)
    {
        IsSuccess = isSuccess;
        AccessToken = accessToken;
        ExpiresInSeconds = expiresInSeconds;
        Error = error;
    }

    public static GoogleTokenRefreshResult Success(string accessToken, int expiresInSeconds) =>
        new(true, accessToken, expiresInSeconds, null);

    public static GoogleTokenRefreshResult Failure(string error) =>
        new(false, null, 0, error);
}
