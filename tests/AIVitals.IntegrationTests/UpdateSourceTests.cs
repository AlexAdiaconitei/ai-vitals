using System.Net;
using System.Text;
using AIVitals.Infrastructure;
using Velopack;
using Velopack.Logging;
using Velopack.Sources;

namespace AIVitals.IntegrationTests;

public sealed class UpdateSourceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "AIVitals.UpdateSource", Guid.NewGuid().ToString("N"));

    [Theory]
    [InlineData("win-x64", "")]
    [InlineData("win-arm64", "/")]
    public async Task Published_feed_and_package_remain_available_when_the_anonymous_GitHub_API_is_rate_limited(
        string channel, string trailingSlash)
    {
        var downloader = new RateLimitedApiDownloader(channel);
        var source = VelopackUpdateService.CreateUpdateSource(VelopackUpdateService.RepositoryUrl + trailingSlash, downloader);
        var logger = new NullVelopackLogger();

        var feed = await source.GetReleaseFeed(logger, "AIVitalsApp", channel);
        var full = Assert.Single(feed.Assets, asset => asset.Type == VelopackAssetType.Full);
        Assert.Equal("0.4.0", full.Version.ToString());
        Assert.Equal($"AIVitalsApp-0.4.0-{channel}-full.nupkg", full.FileName);
        Assert.Equal($"/AlexAdiaconitei/ai-vitals/releases/latest/download/releases.{channel}.json", downloader.Requests[0].AbsolutePath);

        Directory.CreateDirectory(_root);
        var destination = Path.Combine(_root, full.FileName);
        await source.DownloadReleaseEntry(logger, full, destination, _ => { }, CancellationToken.None);

        Assert.Equal("downloaded fixture package", await File.ReadAllTextAsync(destination));
        Assert.Equal($"/AlexAdiaconitei/ai-vitals/releases/latest/download/{full.FileName}", downloader.Requests[^1].AbsolutePath);
        Assert.All(downloader.Requests, uri => Assert.Equal("github.com", uri.Host));
        Assert.Equal(2, downloader.Requests.Count);
    }

    private sealed class RateLimitedApiDownloader(string channel) : IFileDownloader
    {
        public List<Uri> Requests { get; } = [];

        private Uri Record(string url)
        {
            var uri = new Uri(url);
            Requests.Add(uri);
            if (uri.Host == "api.github.com")
                throw new HttpRequestException("403 (rate limit exceeded)", null, HttpStatusCode.Forbidden);
            return uri;
        }

        public Task<string> DownloadString(string url, IDictionary<string, string>? headers = null, double timeout = 30)
        {
            var uri = Record(url);
            Assert.EndsWith($"/releases.{channel}.json", uri.AbsolutePath);
            return Task.FromResult($$"""
                {"Assets":[{"PackageId":"AIVitalsApp","Version":"0.4.0","Type":"Full",
                "FileName":"AIVitalsApp-0.4.0-{{channel}}-full.nupkg","SHA1":"fixture","Size":26}]}
                """);
        }

        public async Task<byte[]> DownloadBytes(string url, IDictionary<string, string>? headers = null, double timeout = 30) =>
            Encoding.UTF8.GetBytes(await DownloadString(url, headers, timeout));

        public Task DownloadFile(string url, string targetFile, Action<int> progress,
            IDictionary<string, string>? headers = null, double timeout = 30, CancellationToken cancelToken = default)
        {
            Record(url);
            return File.WriteAllTextAsync(targetFile, "downloaded fixture package", cancelToken);
        }
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }
}
