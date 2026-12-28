using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Receptionist.Tests;

[Collection("api")]
public class AuthTests(ApiFactory factory)
{
    [Fact]
    public async Task Register_creates_once_then_conflicts()
    {
        var client = factory.CreateClient();
        var request = new
        {
            businessName = "Test Dental",
            timeZone = "Asia/Manila",
            email = $"{Guid.NewGuid():N}@test.com",
            password = "Passw0rd!123"
        };

        var first = await client.PostAsJsonAsync("/auth/register", request);
        var second = await client.PostAsJsonAsync("/auth/register", request);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
    }
}