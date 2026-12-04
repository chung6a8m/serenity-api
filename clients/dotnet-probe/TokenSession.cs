using Duende.IdentityModel.Client;

internal sealed class ReauthenticationRequiredException : Exception;

// A probe process keeps only its own token family in memory.
internal sealed class TokenSession(HttpClient http, string clientId, string endpoint, TokenResponse initial)
{
    private readonly Lock gate = new();
    private TokenSet? tokens = Parse(initial);
    private Task<string>? pending;

    internal Task<string> AccessAsync(bool forceRefresh = false)
    {
        lock (gate)
        {
            if (pending is { IsCompleted: false })
                return pending;
            if (tokens is null)
                return Task.FromException<string>(new ReauthenticationRequiredException());
            if (!forceRefresh && tokens.Lifetime - TimeProvider.System.GetElapsedTime(tokens.Received) > TimeSpan.FromSeconds(30))
                return Task.FromResult(tokens.Access);

            pending = RotateAsync(tokens.Refresh);
            return pending;
        }
    }

    private async Task<string> RotateAsync(string previousRefresh)
    {
        try
        {
            var response = await http.RequestRefreshTokenAsync(new RefreshTokenRequest
            {
                Address = endpoint,
                ClientId = clientId,
                ClientCredentialStyle = ClientCredentialStyle.PostBody,
                RefreshToken = previousRefresh
            });
            var replacement = Parse(response);
            if (string.Equals(replacement.Refresh, previousRefresh, StringComparison.Ordinal))
                throw new ReauthenticationRequiredException();

            lock (gate)
                tokens = replacement;
            return replacement.Access;
        }
        catch (Exception exception) when (exception is ReauthenticationRequiredException or HttpRequestException or OperationCanceledException)
        {
            // An ambiguous result may have consumed the refresh token at the authority.
            lock (gate)
                tokens = null;
            throw new ReauthenticationRequiredException();
        }
    }

    private static TokenSet Parse(TokenResponse response)
    {
        if (response.IsError || !string.Equals(response.TokenType, "Bearer", StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrEmpty(response.AccessToken) || string.IsNullOrEmpty(response.RefreshToken) || response.ExpiresIn <= 0)
            throw new ReauthenticationRequiredException();

        return new TokenSet(response.AccessToken, response.RefreshToken, TimeProvider.System.GetTimestamp(),
            TimeSpan.FromSeconds(response.ExpiresIn));
    }

    private sealed record TokenSet(string Access, string Refresh, long Received, TimeSpan Lifetime);
}
