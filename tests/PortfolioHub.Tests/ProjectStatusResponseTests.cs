using PortfolioHub.Models;

namespace PortfolioHub.Tests;

[TestClass]
public sealed class ProjectStatusResponseTests
{
    [TestMethod]
    public void GetEffectiveStatusReturnsUnknownWhenLastCheckIsOlderThanFifteenMinutes()
    {
        var now = DateTimeOffset.UtcNow;
        var status = new ProjectStatusResponse("test", "up", now.AddMinutes(-15).AddSeconds(-1), 120);

        Assert.AreEqual("unknown", status.GetEffectiveStatus(now));
    }

    [TestMethod]
    public void GetEffectiveStatusKeepsWakingAndRecentUpStatuses()
    {
        var now = DateTimeOffset.UtcNow;
        var waking = new ProjectStatusResponse("waking", "waking", now.AddHours(-1), null);
        var recentlyUp = new ProjectStatusResponse("up", "up", now.AddMinutes(-15), 120);

        Assert.AreEqual("waking", waking.GetEffectiveStatus(now));
        Assert.AreEqual("up", recentlyUp.GetEffectiveStatus(now));
    }
}
