using Xunit;

namespace Airlock.Tests;

public class InspectionTests
{
    private static readonly Instance First = new(123, DateTimeOffset.UnixEpoch);
    private static Service Observe(Instance key, int port) =>
        new(key, [new(key.Pid, "IPv4", "127.0.0.1", port)]);

    [Fact]
    public void BackgroundEvidenceMakesProjectSearchableAndRefreshReplacesMutableFields()
    {
        var catalog = new Catalog();
        catalog.Refresh([Observe(First, 5173)]);
        Assert.False(catalog.Items[First].Matches("site-a", ServiceView.Aplicativos));
        catalog.Apply(First, new("node.exe", "site-a", "Vite", "package.json"));
        Assert.True(catalog.Items[First].Matches("site-a", ServiceView.Aplicativos));
        catalog.Refresh([Observe(First, 5174)]);
        catalog.Apply(First, new(null, null, null, "Manifesto indisponível"));
        var current = catalog.Items[First];
        Assert.Equal("node.exe", current.Title);
        Assert.False(current.Matches("site-a", ServiceView.Aplicativos));
        Assert.False(current.Matches("5173", ServiceView.Aplicativos));
        Assert.True(current.Matches("5174", ServiceView.Aplicativos));
    }

    [Fact]
    public void LateEvidenceCannotAttachToReusedPid()
    {
        var catalog = new Catalog();
        catalog.Refresh([Observe(First, 46241)]);
        var next = First with { Created = First.Created!.Value.AddTicks(1) };
        catalog.Refresh([Observe(next, 46241)]);
        Assert.False(catalog.Apply(First, new("node.exe", "site-a", "Vite", "")));
        Assert.Null(catalog.Items[next].Info);
    }

    [Fact]
    public void ExactPortFindsHiddenSystemListenerWithUnknownIdentity()
    {
        var system = Observe(new(4, null), 443);
        Assert.False(system.Matches("", ServiceView.Aplicativos));
        Assert.True(system.Matches(":443", ServiceView.Aplicativos));
        Assert.False(system.Matches("44", ServiceView.Aplicativos));
        Assert.True(system.Matches("", ServiceView.Todos));
    }
    [Fact]
    public void DevelopmentShowsRecognizedServersAndOnlyExactPortsFromOtherViews()
    {
        var node = Observe(First, 46243) with { Info = new("node.exe", "frontend", "Node.js", "") };
        Assert.False(node.Matches("4624", ServiceView.Desenvolvimento));
        Assert.False(node.Matches("frontend", ServiceView.Desenvolvimento));
        Assert.True(node.Matches(":46243", ServiceView.Desenvolvimento));
        Assert.True(node.Matches("4624", ServiceView.Aplicativos));
        var angular = node with { Info = node.Info with { Technology = "Angular" } };
        Assert.True(angular.Matches("", ServiceView.Desenvolvimento));
    }
}

