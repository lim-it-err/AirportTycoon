using AirportTycoon.Game.Runtime;
using Xunit;

namespace AirportTycoon.Core.Tests;

public sealed class Tkt032UxFeedbackTests
{
    [Fact]
    public void ToastExpiryPolicyKeepsErrorsButExpiresInfoAndWarnings()
    {
        Assert.Equal(TimeSpan.FromSeconds(5), ToastExpiryPolicy.GetLifetime("Info"));
        Assert.Equal(TimeSpan.FromSeconds(10), ToastExpiryPolicy.GetLifetime("Warning"));
        Assert.Null(ToastExpiryPolicy.GetLifetime("Error"));
    }
}
