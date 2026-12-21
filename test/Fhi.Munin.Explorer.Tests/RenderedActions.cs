using Bunit;
using Microsoft.AspNetCore.Components;

namespace Fhi.Munin.Explorer.Tests;

internal static class RenderedActions
{
    // Find and act in one turn of the renderer: bUnit lets a replaced handler's id go at once, where Blazor Server keeps
    // it until the browser has acknowledged the render, so a stale element throws in a test only (Fhi.Metadata-eeuey.171).
    internal static void Act<TComponent>(this IRenderedComponent<TComponent> cut, Action findAndAct)
        where TComponent : IComponent =>
        cut.InvokeAsync(findAndAct).GetAwaiter().GetResult();
}
