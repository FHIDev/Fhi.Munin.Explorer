namespace Fhi.Munin.Explorer.Blazor;

/// <summary>Whether the host offers the MeSH condition in avansert søk (<see cref="Client.MuninExplorerFeatures.MeshSearch"/>); absent means off.</summary>
internal sealed record MeshSearchSwitch(bool On);
