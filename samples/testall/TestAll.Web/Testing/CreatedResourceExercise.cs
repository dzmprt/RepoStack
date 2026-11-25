using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace TestAll.Web.Testing;

public static class CreatedResourceExercise
{
    public static async Task<(HttpStatusCode StatusCode, JsonElement Resource)> ReadCreatedResourceAsync(
        HttpClient client,
        string route,
        object payload,
        CancellationToken cancellationToken)
    {
        using var created = await client.PostAsJsonAsync(route, payload, cancellationToken);
        if (created.StatusCode != HttpStatusCode.Created)
        {
            throw new InvalidOperationException(
                $"POST {route} returned {created.StatusCode}: " +
                await created.Content.ReadAsStringAsync(cancellationToken));
        }

        var requestUri = created.RequestMessage?.RequestUri ??
            throw new InvalidOperationException($"Could not determine the request URI for POST {route}.");
        var location = created.Headers.Location ??
            throw new InvalidOperationException($"POST {route} did not return Location.");
        using var retrieved = await client.GetAsync(new Uri(requestUri, location), cancellationToken);
        return (retrieved.StatusCode,
            await retrieved.Content.ReadFromJsonAsync<JsonElement>(cancellationToken));
    }
}
