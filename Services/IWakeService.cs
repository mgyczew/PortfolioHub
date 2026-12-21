using PortfolioHub.Models;

namespace PortfolioHub.Services;

public interface IWakeService
{
    int WakeAll();
    bool Wake(string id);
    IReadOnlyList<ProjectStatusResponse> GetStatuses();
}
