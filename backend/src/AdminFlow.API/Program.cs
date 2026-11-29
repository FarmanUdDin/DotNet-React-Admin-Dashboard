using AdminFlow.API.Extensions;
using AdminFlow.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

// ---- Services --------------------------------------------------------------
builder.Services.AddApiServices(builder.Configuration);
builder.Services.AddInfrastructure(builder.Configuration);

var app = builder.Build();

// ---- Maintenance command: `dotnet run -- --seed` seeds roles/admin and exits -----
if (WebApplicationExtensions.IsSeedCommand(args))
{
    return await app.RunIdentitySeedAsync();
}

// ---- HTTP pipeline ---------------------------------------------------------
app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "AdminFlow API v1");
        options.DocumentTitle = "AdminFlow API";
    });
}
else
{
    app.UseHsts();
}

app.UseHttpsRedirection();

// Routing is added implicitly by WebApplication before this point, so CORS, rate limiting
// and authorization all see the selected endpoint and its metadata.
app.UseCors(ServiceCollectionExtensions.FrontendCorsPolicy);
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapAdminFlowHealthChecks();

await app.RunAsync();
return 0;

/// <summary>Entry point; public and partial so integration tests can host the API.</summary>
public partial class Program;
