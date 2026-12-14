namespace Fhi.Munin.Explorer.Blazor;

/// <summary>Whether a saved list's ended variables are marked, counted, drawn and downloaded apart (<see cref="Client.MuninExplorerFeatures.EndedVariablesSection"/>); absent means off.</summary>
internal sealed record EndedVariablesSwitch(bool On);
