using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using AdminFlow.Application.Features.Authentication.DTOs;

namespace AdminFlow.API.Tests.Support;

/// <summary>Thin helpers over the authentication endpoints, with explicit cookie handling.</summary>
public static class AuthApi
{
    public const string RefreshCookieName = "__Secure-AdminFlow-RefreshToken";

    public static Task<HttpResponseMessage> LoginAsync(this HttpClient client, string email, string password) =>
        client.PostAsJsonAsync("/api/v1/auth/login", new { email, password });

    public static async Task<Session> LoginSuccessfullyAsync(this HttpClient client, TestUser user)
    {
        var response = await client.LoginAsync(user.Email, user.Password);
        response.EnsureSuccessStatusCode();
        return await Session.FromAsync(response);
    }

    public static Task<HttpResponseMessage> RefreshAsync(
        this HttpClient client,
        string? refreshToken,
        bool includeCsrfHeader = true,
        string? origin = null) =>
        client.SendAsync(CookieRequest("/api/v1/auth/refresh", refreshToken, includeCsrfHeader, origin));

    public static Task<HttpResponseMessage> LogoutAsync(this HttpClient client, string? refreshToken) =>
        client.SendAsync(CookieRequest("/api/v1/auth/logout", refreshToken, includeCsrfHeader: true, origin: null));

    public static Task<HttpResponseMessage> GetWithTokenAsync(this HttpClient client, string url, string? accessToken)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (accessToken is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        }

        return client.SendAsync(request);
    }

    public static Task<HttpResponseMessage> ChangePasswordAsync(
        this HttpClient client, string accessToken, string current, string newPassword, string? confirm = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/change-password")
        {
            Content = JsonContent.Create(new
            {
                currentPassword = current,
                newPassword,
                confirmNewPassword = confirm ?? newPassword
            })
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client.SendAsync(request);
    }

    /// <summary>The Set-Cookie header for the refresh token, or null.</summary>
    public static string? GetRefreshSetCookie(this HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var values)
            ? values.FirstOrDefault(v => v.StartsWith(RefreshCookieName + "=", StringComparison.Ordinal))
            : null;

    public static string? GetRefreshCookieValue(this HttpResponseMessage response)
    {
        var header = response.GetRefreshSetCookie();
        if (header is null)
        {
            return null;
        }

        var value = header[(RefreshCookieName.Length + 1)..].Split(';')[0];
        return value.Length == 0 ? null : value;
    }

    public static async Task<string?> GetProblemCodeAsync(this HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.TryGetProperty("code", out var code) ? code.GetString() : null;
    }

    private static HttpRequestMessage CookieRequest(string url, string? refreshToken, bool includeCsrfHeader, string? origin)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url);
        if (refreshToken is not null)
        {
            request.Headers.Add("Cookie", $"{RefreshCookieName}={refreshToken}");
        }

        if (includeCsrfHeader)
        {
            request.Headers.Add("X-Requested-With", "XMLHttpRequest");
        }

        if (origin is not null)
        {
            request.Headers.Add("Origin", origin);
        }

        return request;
    }
}

/// <summary>Result of a successful login or refresh.</summary>
public sealed record Session(AuthResponse Auth, string RefreshToken, string SetCookieHeader)
{
    public string AccessToken => Auth.AccessToken;

    public static async Task<Session> FromAsync(HttpResponseMessage response)
    {
        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>()
            ?? throw new InvalidOperationException("Empty auth response.");

        return new Session(
            auth,
            response.GetRefreshCookieValue() ?? throw new InvalidOperationException("No refresh cookie was set."),
            response.GetRefreshSetCookie()!);
    }
}
