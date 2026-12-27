using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;

namespace PortfolioHub.Services;

public sealed class GitHubRepositoryMetadataService(
    HttpClient httpClient,
    IMemoryCache cache,
    ILogger<GitHubRepositoryMetadataService> logger) : IGitHubRepositoryMetadataService
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromHours(6);

    public async Task<GitHubRepositoryMetadata?> GetMetadataAsync(
        string? repositoryUrl,
        CancellationToken cancellationToken)
    {
        if (!TryGetRepositoryPath(repositoryUrl, out var owner, out var repository))
            return null;

        var cacheKey = $"github-repository:{owner}/{repository}";
        if (cache.TryGetValue(cacheKey, out GitHubRepositoryMetadata? cachedMetadata))
            return cachedMetadata;

        try
        {
            var metadata = await FetchMetadataAsync(owner, repository, cancellationToken);
            if (metadata is not null)
                cache.Set(cacheKey, metadata, CacheDuration);

            return metadata;
        }
        catch (HttpRequestException exception)
        {
            logger.LogWarning(exception, "Unable to fetch metadata for GitHub repository {Owner}/{Repository}", owner, repository);
            return null;
        }
        catch (JsonException exception)
        {
            logger.LogWarning(exception, "GitHub returned invalid metadata for repository {Owner}/{Repository}", owner, repository);
            return null;
        }
        catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(exception, "Timed out fetching metadata for GitHub repository {Owner}/{Repository}", owner, repository);
            return null;
        }
    }

    private async Task<GitHubRepositoryMetadata?> FetchMetadataAsync(
        string owner,
        string repository,
        CancellationToken cancellationToken)
    {
        var repositoryPath = $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(repository)}";
        using var repositoryResponse = await httpClient.GetAsync(repositoryPath, cancellationToken);
        if (!repositoryResponse.IsSuccessStatusCode)
        {
            logger.LogWarning(
                "GitHub returned status {StatusCode} for repository {Owner}/{Repository}",
                (int)repositoryResponse.StatusCode, owner, repository);
            return null;
        }

        var repositoryInfo = await repositoryResponse.Content
            .ReadFromJsonAsync<RepositoryResponse>(cancellationToken: cancellationToken);
        if (repositoryInfo is null)
            throw new JsonException("GitHub returned an empty repository response.");

        using var languagesResponse = await httpClient.GetAsync($"{repositoryPath}/languages", cancellationToken);
        if (!languagesResponse.IsSuccessStatusCode)
        {
            logger.LogWarning(
                "GitHub returned status {StatusCode} for languages of repository {Owner}/{Repository}",
                (int)languagesResponse.StatusCode, owner, repository);
            return new GitHubRepositoryMetadata(repositoryInfo.Description, []);
        }

        var languageBytes = await languagesResponse.Content
            .ReadFromJsonAsync<Dictionary<string, long>>(cancellationToken: cancellationToken);
        var languages = languageBytes?
            .OrderByDescending(language => language.Value)
            .Select(language => language.Key)
            .ToArray() ?? [];

        return new GitHubRepositoryMetadata(repositoryInfo.Description, languages);
    }

    private static bool TryGetRepositoryPath(string? repositoryUrl, out string owner, out string repository)
    {
        owner = string.Empty;
        repository = string.Empty;

        if (!Uri.TryCreate(repositoryUrl, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps ||
            !uri.IsDefaultPort ||
            !string.IsNullOrEmpty(uri.UserInfo) ||
            !uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase))
            return false;

        var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length != 2)
            return false;

        owner = Uri.UnescapeDataString(segments[0]);
        repository = Uri.UnescapeDataString(segments[1]);
        if (repository.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
            repository = repository[..^4];

        if (string.IsNullOrWhiteSpace(owner) || string.IsNullOrWhiteSpace(repository) ||
            owner.Contains('/') || repository.Contains('/'))
        {
            owner = string.Empty;
            repository = string.Empty;
            return false;
        }

        return true;
    }

    private sealed record RepositoryResponse(string? Description);
}
