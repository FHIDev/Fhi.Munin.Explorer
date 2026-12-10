namespace Fhi.Munin.Explorer.Blazor;

/// <summary>Whether the host shows a kilde's places (<see cref="Client.MuninExplorerFeatures.KildePlaces"/>); absent means off.</summary>
internal sealed record KildePlacesSwitch(bool On);
