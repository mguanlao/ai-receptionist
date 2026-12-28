using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Receptionist.Api.Data;
using Receptionist.Api.Data.Entities;

namespace Receptionist.Tests;

[Collection("api")]
public class TenantIsolationTests(ApiFactory factory)
{
    private record Registered(Guid TenantId);
    private record LoggedIn(string AccessToken);

    private async Task<(HttpClient Client, Guid TenantId)> SignUp()
    {
        var client = factory.CreateClient();
        var email = $"{Guid.NewGuid():N}@test.com";
        const string password = "Passw0rd!123";

        var register = await client.PostAsJsonAsync("/auth/register",
            new { businessName = "Test", timeZone = "Asia/Manila", email, password });
        var tenant = await register.Content.ReadFromJsonAsync<Registered>();

        var login = await client.PostAsJsonAsync("/auth/login", new { email, password });
        var token = await login.Content.ReadFromJsonAsync<LoggedIn>();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", token!.AccessToken);

        return (client, tenant!.TenantId);
    }

    [Fact]
    public async Task Tenant_cannot_read_another_tenants_conversation()
    {
        var a = await SignUp();
        var b = await SignUp();
        var id = Guid.NewGuid();

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Add(new Conversation { Id = id, TenantId = b.TenantId, CallerNumber = "+10000000000" });
            await db.SaveChangesAsync();
        }

        var asOwner = await b.Client.GetAsync($"/conversations/{id}");
        var asOther = await a.Client.GetAsync($"/conversations/{id}");

        Assert.Equal(HttpStatusCode.OK, asOwner.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, asOther.StatusCode);
    }
}