namespace TestAll.Tests;

public sealed class ApiFixture : IAsyncLifetime
{
    private HttpClient? client;

    public HttpClient Client =>
        client ?? throw new InvalidOperationException("The API fixture has not been initialized.");

    public async Task InitializeAsync()
    {
        var baseUrl =
            Environment.GetEnvironmentVariable("TEST_WEB_URL") ??
            Environment.GetEnvironmentVariable("services__web__https__0") ??
            Environment.GetEnvironmentVariable("services__web__http__0") ??
            throw new InvalidOperationException(
                "The Web API URL is unavailable. Run the Aspire AppHost or set TEST_WEB_URL.");

        client = new HttpClient
        {
            BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/"),
            Timeout = TimeSpan.FromSeconds(30)
        };

        for (var attempt = 0; attempt < 30; attempt++)
        {
            try
            {
                using var response = await client.GetAsync("health");
                if (response.IsSuccessStatusCode)
                {
                    return;
                }
            }
            catch (HttpRequestException)
            {
                // The resource may still be starting.
            }

            await Task.Delay(250);
        }

        throw new InvalidOperationException($"The Web API at {baseUrl} did not become healthy.");
    }

    public Task DisposeAsync()
    {
        client?.Dispose();
        return Task.CompletedTask;
    }
}
