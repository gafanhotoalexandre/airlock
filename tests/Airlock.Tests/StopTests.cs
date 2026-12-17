using Xunit;
namespace Airlock.Tests;

public class StopTests
{
    private static readonly Listener Endpoint = new(333, "IPv4", "127.0.0.1", 46241);
    private static readonly Service Target = new(new(333, DateTimeOffset.UnixEpoch), [Endpoint]);
    [Fact]
    public void RefusesReusedPid() => Assert.False(StopAction.Matches(Target,
        DateTimeOffset.UnixEpoch.AddTicks(1), true, ([Endpoint], "")));
    [Fact]
    public void RequiresCompleteUnchangedEndpoints()
    {
        Assert.False(StopAction.Matches(Target, Target.Key.Created, true, ([Endpoint], "IPv6 indisponível")));
        Assert.False(StopAction.Matches(Target, Target.Key.Created, true, ([Endpoint with { Port = 46242 }], "")));
        Assert.True(StopAction.Matches(Target, Target.Key.Created, true, ([Endpoint], "")));
    }
    [Fact]
    public void InsufficientEvidenceBlocksEvenWithMatchingEndpoints() =>
        Assert.False(StopAction.Matches(Target, Target.Key.Created, false, ([Endpoint], "")));
}
