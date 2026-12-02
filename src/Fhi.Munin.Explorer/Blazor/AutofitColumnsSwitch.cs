namespace Fhi.Munin.Explorer.Blazor;

/// <summary>Whether the result list draws autofit columns (<see cref="Client.MuninExplorerFeatures.AutofitColumns"/>); absent means off.</summary>
internal sealed record AutofitColumnsSwitch(bool On);
