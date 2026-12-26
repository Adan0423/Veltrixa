using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace Veltrixa.Services;

public sealed class UpdateService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };

    public sealed class GitHubRelease
    {
        [JsonPropertyName("tag_name")]
        public string? TagName { get; set; }

        [JsonPropertyName("html_url")]
        public string? HtmlUrl { get; set; }
    }

    public async Task<(bool Available, string? Version, string? Url)> CheckAsync(
        Version currentVersion,
        CancellationToken cancellationToken = default)
    {
        try
        {
            Http.DefaultRequestHeaders.UserAgent.ParseAdd("Veltrixa-Updater");
            var release = await Http.GetFromJsonAsync<GitHubRelease>(
                "https://api.github.com/repos/Adan0423/Veltrixa/releases/latest",
                cancellationToken);
            var text = release?.TagName?.TrimStart('v', 'V');
            if (release is null || !Version.TryParse(text, out var latest))
                return (false, null, null);
            return latest > currentVersion
                ? (true, latest.ToString(), release.HtmlUrl)
                : (false, latest.ToString(), release.HtmlUrl);
        }
        catch (Exception ex)
        {
            LoggingService.Write("Update", ex);
            return (false, null, null);
        }
    }
}
