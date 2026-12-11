namespace Fhi.Munin.Explorer.Blazor;

/// <summary>Whether the host shows the searchable list picker (<see cref="Client.MuninExplorerFeatures.ListPicker"/>); absent means off.</summary>
internal sealed record ListPickerSwitch(bool On);
