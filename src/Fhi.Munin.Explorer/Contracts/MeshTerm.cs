using System.Text.Json.Serialization;

namespace Fhi.Munin.Explorer.Contracts;

/// <summary>
/// A MeSH descriptor as <c>GET api/explorer/mesh/search</c> lists it for the avansert søk term picker, and as
/// <see cref="DatasamlingDetail.MeshTags"/> carries the terms tagged on a datasamling.
/// </summary>
public sealed record MeshTerm
{
    /// <summary>NLM's descriptor id, for example <c>D003920</c>; the value a <c>mesh</c> condition takes.</summary>
    [JsonPropertyName("deskriptorId")] public string DescriptorId { get; init; } = "";

    /// <summary>The Norwegian name, or the English one where the descriptor has no Norwegian name.</summary>
    [JsonPropertyName("navn")] public string Name { get; init; } = "";

    /// <summary>The English name.</summary>
    [JsonPropertyName("navnEngelsk")] public string EnglishName { get; init; } = "";

    /// <summary>Whether <see cref="Name"/> is Norwegian; false when it falls back to the English name.</summary>
    [JsonPropertyName("harNorskNavn")] public bool HasNorwegianName { get; init; }
}
