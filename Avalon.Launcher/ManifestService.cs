using System.Net.Http;
using System.Text.Json;

namespace Avalon.Launcher;

public class ManifestService
{
    private readonly HttpClient _httpClient;

    public ManifestService()
    {
        _httpClient = new HttpClient
        {
            BaseAddress = new Uri(LauncherSettings.DistributionServer),
            Timeout = TimeSpan.FromMinutes(5)
        };
    }

    public async Task<ModpackManifest> GetManifestAsync()
    {
        using var response = await _httpClient.GetAsync("api/manifest");

        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync();

        var manifest = await JsonSerializer.DeserializeAsync<ModpackManifest>(
            stream,
            new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });

        return manifest ?? throw new InvalidOperationException(
            "The distribution server returned an empty manifest.");
    }
}
