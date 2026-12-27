namespace PortfolioHub.Services;

public sealed record GitHubRepositoryMetadata(string? Description, IReadOnlyList<string> Languages);

public interface IGitHubRepositoryMetadataService
{
    Task<GitHubRepositoryMetadata?> GetMetadataAsync(string? repositoryUrl, CancellationToken cancellationToken);
}
