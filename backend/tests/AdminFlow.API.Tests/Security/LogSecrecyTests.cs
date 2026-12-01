using System.Net;
using System.Net.Http.Json;
using AdminFlow.API.Tests.Business;
using AdminFlow.API.Tests.Support;
using AdminFlow.Application.Features.Users;
using AdminFlow.Infrastructure.Identity;

namespace AdminFlow.API.Tests.Security;

/// <summary>
/// Runs every flow that handles a secret with logging at Trace level, then checks that no log entry
/// (message, structured value, scope or exception) contains a password or token.
/// </summary>
public sealed class LogSecrecyTests(LogCapturingApiFactory factory) : IClassFixture<LogCapturingApiFactory>
{
    [Fact]
    public async Task Passwords_and_tokens_are_never_written_to_logs()
    {
        var secrets = new List<string>();
        var client = factory.CreateApiClient();

        // Failed and successful sign-in.
        var user = await factory.CreateUserAsync(RoleNames.Manager);
        secrets.Add(user.Password);
        const string wrongPassword = "Wrong-Guess-Pa55!";
        secrets.Add(wrongPassword);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.LoginAsync(user.Email, wrongPassword)).StatusCode);
        var session = await client.LoginSuccessfullyAsync(user);
        secrets.Add(session.AccessToken);
        secrets.Add(session.RefreshToken);

        // Refresh rotation, then reuse of the rotated token (theft detection path).
        var refreshed = await client.RefreshAsync(session.RefreshToken);
        var rotated = await Session.FromAsync(refreshed);
        secrets.Add(rotated.AccessToken);
        secrets.Add(rotated.RefreshToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.RefreshAsync(session.RefreshToken)).StatusCode);

        // Invitation: setup token and the chosen password.
        var admin = await BusinessApi.SignInAdminAsync(factory);
        var created = await BusinessApi.ReadCreatedAsync<CreatedUserResponse>(await admin.PostAsync("/api/v1/users", new
        {
            firstName = "Log",
            lastName = "Probe",
            email = $"log-{BusinessApi.Unique()}@adminflow.test",
            roles = new[] { RoleNames.Staff }
        }));
        const string chosenPassword = "Invited-Pa55word!";
        secrets.Add(created.PasswordSetup.Token);
        secrets.Add(chosenPassword);
        var setup = await factory.CreateApiClient().PostAsJsonAsync("/api/v1/auth/setup-password", new
        {
            email = created.User.Email,
            token = created.PasswordSetup.Token,
            newPassword = chosenPassword,
            confirmNewPassword = chosenPassword
        });
        Assert.Equal(HttpStatusCode.NoContent, setup.StatusCode);

        // Password change.
        const string changedPassword = "Changed-Pa55word!";
        secrets.Add(changedPassword);
        var invited = await factory.CreateApiClient().LoginSuccessfullyAsync(new TestUser(created.User.Id, created.User.Email, chosenPassword));
        Assert.Equal(HttpStatusCode.NoContent,
            (await factory.CreateApiClient().ChangePasswordAsync(invited.AccessToken, chosenPassword, changedPassword)).StatusCode);
        secrets.Add(invited.AccessToken);
        secrets.Add(invited.RefreshToken);

        var entries = factory.Logs.Entries.ToList();
        Assert.NotEmpty(entries);
        foreach (var secret in secrets.Distinct())
        {
            var leaked = entries.FirstOrDefault(e => e.Contains(secret, StringComparison.Ordinal));
            Assert.True(leaked is null, $"A secret was written to the log: {leaked?[..Math.Min(leaked.Length, 200)]}");
        }
    }
}
