using System.Net;
using System.Text;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using PortfolioHub.Services;

namespace PortfolioHub.Tests;

[TestClass]
public sealed class GitHubRepositoryMetadataServiceTests
{
    [TestMethod]
    public async Task GetMetadataReturnsRepositoryDescriptionAndLanguagesAndCachesResult()
    {
        var handler = new GitHubApiHandler();
        using var client = new HttpClient(handler) { BaseAddress = new Uri("https://api.github.com/") };
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var service = new GitHubRepositoryMetadataService(client, cache,
            NullLogger<GitHubRepositoryMetadataService>.Instance);

        var metadata = await service.GetMetadataAsync(
            "https://github.com/example/sample.git", CancellationToken.None);
        var cachedMetadata = await service.GetMetadataAsync(
            "https://github.com/example/sample", CancellationToken.None);

        Assert.IsNotNull(metadata);
        Assert.AreEqual("Project description", metadata.Description);
        CollectionAssert.AreEqual(new[] { "C#", "JavaScript" }, metadata.Languages.ToArray());
        Assert.AreSame(metadata, cachedMetadata);
        Assert.AreEqual(2, handler.RequestCount);
    }

    [TestMethod]
    public async Task GetMetadataIgnoresUrlsOutsideGitHub()
    {
        var handler = new GitHubApiHandler();
        using var client = new HttpClient(handler) { BaseAddress = new Uri("https://api.github.com/") };
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var service = new GitHubRepositoryMetadataService(client, cache,
            NullLogger<GitHubRepositoryMetadataService>.Instance);

        var metadata = await service.GetMetadataAsync(
            "https://example.com/owner/repository", CancellationToken.None);

        Assert.IsNull(metadata);
        Assert.AreEqual(0, handler.RequestCount);
    }

    private sealed class GitHubApiHandler : HttpMessageHandler
    {
        public int RequestCount { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            RequestCount++;
            var content = request.RequestUri!.AbsolutePath.EndsWith("/languages", StringComparison.Ordinal)
                ? "{\"C#\":1000,\"JavaScript\":200}"
                : "{\"description\":\"Project description\"}";

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(content, Encoding.UTF8, "application/json")
            });
        }
    }
}
