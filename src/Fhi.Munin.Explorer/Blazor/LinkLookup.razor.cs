using Fhi.Munin.Explorer.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Blazor;

/// <summary>
/// A link by code while it is looked up, and the way out when the lookup failed. The explorer that mounts it leaves the
/// address alone meanwhile, so loading the page again asks for the same thing (Fhi.Metadata-l9l2n.258). Public only
/// because a Razor component must be: a host has no need to mount it itself.
/// </summary>
public sealed partial class LinkLookup : ComponentBase, IDisposable
{
    [Inject] private IServiceProvider Services { get; set; } = default!;

    /// <inheritdoc cref="VariableSearch.Language"/>
    [Parameter] public string? Language { get; set; }

    /// <summary>Whether a lookup is out, the first or a retry.</summary>
    [Parameter] public bool Loading { get; set; }

    /// <summary>What the status says while a lookup is out.</summary>
    [Parameter, EditorRequired] public string LoadingText { get; set; } = "";

    /// <summary>What the last lookup failed with, kept while a retry runs; null when none has failed.</summary>
    [Parameter] public Exception? Failure { get; set; }

    /// <summary>Raised when the reader asks for the lookup again, never while one is out or a refusal's wait runs.</summary>
    [Parameter] public EventCallback Retry { get; set; }

    private readonly ThrottlePause _pause = new();

    private Exception? _seen;

    private Texts T => Texts.For(Language);

    private string Sentence => Failure is MuninExplorerRateLimitedException ? T.RateLimitError : T.LinkLookupError;

    private bool CanRetry => !Loading && !_pause.On;

    protected override void OnParametersSet()
    {
        if (ReferenceEquals(_seen, Failure))
        {
            return;
        }

        _seen = Failure;
        _pause.End();
        if (Failure is MuninExplorerRateLimitedException refusal)
        {
            _pause.Start(refusal, Services.GetService<TimeProvider>() ?? TimeProvider.System, InvokeAsync, StateHasChanged);
        }
    }

    // aria-disabled stops no click, so the refusal lives here.
    private Task RetryAsync() => CanRetry ? Retry.InvokeAsync() : Task.CompletedTask;

    /// <inheritdoc/>
    public void Dispose() => _pause.Dispose();
}
