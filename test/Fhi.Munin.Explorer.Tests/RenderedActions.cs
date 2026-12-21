using Bunit;
using Microsoft.AspNetCore.Components;

namespace Fhi.Munin.Explorer.Tests;

internal static class RenderedActions
{
    /// <summary>Finds and acts on an element in one turn of the renderer, so no render can come between the two.</summary>
    /// <remarks>bUnit lets a replaced handler's id go at once, where a browser keeps it until it has acknowledged the
    /// render, so an element found before a render that a handler's tail still sends throws in a test only
    /// (Fhi.Metadata-eeuey.171).</remarks>
    internal static void Act<TComponent>(this IRenderedComponent<TComponent> cut, Action findAndAct)
        where TComponent : IComponent =>
        cut.InvokeAsync(findAndAct).GetAwaiter().GetResult();
}
