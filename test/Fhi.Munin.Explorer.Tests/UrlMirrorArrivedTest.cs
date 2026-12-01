using Fhi.Munin.Explorer.Blazor;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>
/// Back or Forward lands the browser on an address the component then writes again, late: a reader
/// already gone Forward had the entry they reached overwritten with the one they left.
/// </summary>
public class UrlMirrorArrivedTest
{
    private static UrlMirror Mirror(string address) =>
        new(new Uri(address), new RefusingJsRuntime(new InvalidOperationException("written")), name => name == "kilde");

    [Fact]
    public async Task MirrorAsync_WhenTheArrivedAddressIsWrittenAgain_ThenNothingReachesTheBrowser()
    {
        var mirror = Mirror("https://host.example/kilder?ref=1&kilde=a");

        mirror.Arrived();

        await mirror.MirrorAsync("kilde=a");
    }

    [Fact]
    public async Task MirrorAsync_WhenTheStateMovesOnAfterArriving_ThenItIsWritten()
    {
        var mirror = Mirror("https://host.example/kilder?ref=1&kilde=a");

        mirror.Arrived();

        await Assert.ThrowsAsync<InvalidOperationException>(() => mirror.MirrorAsync("kilde=b").AsTask());
    }

    [Fact]
    public async Task MirrorAsync_WithoutArriving_ThenTheFirstWriteStillReachesTheBrowser()
    {
        var mirror = Mirror("https://host.example/kilder?ref=1&kilde=a");

        await Assert.ThrowsAsync<InvalidOperationException>(() => mirror.MirrorAsync("kilde=a").AsTask());
    }

    [Fact]
    public async Task MirrorAsync_WhenTheArrivedAddressIsWrittenWithoutTheDroppedKey_ThenNothingReachesTheBrowser()
    {
        // A remount that drops a used listeId would otherwise write at once, over an entry a quick Forward reached.
        var mirror = new UrlMirror(
            new Uri("https://host.example/kilder?ref=1&kilde=a&listeId=x#s"),
            new RefusingJsRuntime(new InvalidOperationException("written")),
            name => name is "kilde" or "listeId");

        mirror.Arrived(dropped: "listeId");

        await mirror.MirrorAsync("kilde=a");
    }

    [Fact]
    public async Task MirrorAsync_WhenTheKeyWasDroppedAndTheStateStillCarriesIt_ThenItIsWritten()
    {
        var mirror = new UrlMirror(
            new Uri("https://host.example/kilder?kilde=a&listeId=x"),
            new RefusingJsRuntime(new InvalidOperationException("written")),
            name => name is "kilde" or "listeId");

        mirror.Arrived(dropped: "listeId");

        await Assert.ThrowsAsync<InvalidOperationException>(() => mirror.MirrorAsync("kilde=a&listeId=x").AsTask());
    }

    [Fact]
    public async Task MirrorAsync_WhenTheDroppedKeyArrivedInOtherCase_ThenNothingReachesTheBrowser()
    {
        // ExplorerUrlState reads LISTEID as listeId, so the remount drops it under that spelling too.
        var mirror = new UrlMirror(
            new Uri("https://host.example/kilder?kilde=a&LISTEID=x"),
            new RefusingJsRuntime(new InvalidOperationException("written")),
            name => name is "kilde" || string.Equals(name, "listeId", StringComparison.OrdinalIgnoreCase));

        mirror.Arrived(dropped: "listeId");

        await mirror.MirrorAsync("kilde=a");
    }

    [Fact]
    public async Task MirrorAsync_WhenTheDroppedKeyWasTheWholeQuery_ThenNothingReachesTheBrowser()
    {
        // The plain own-list link: with nothing left, the recorded address must be the bare path, not "/kilder?".
        var mirror = new UrlMirror(
            new Uri("https://host.example/kilder?listeId=x#s"),
            new RefusingJsRuntime(new InvalidOperationException("written")),
            name => name is "kilde" or "listeId");

        mirror.Arrived(dropped: "listeId");

        await mirror.MirrorAsync("");
    }
}
