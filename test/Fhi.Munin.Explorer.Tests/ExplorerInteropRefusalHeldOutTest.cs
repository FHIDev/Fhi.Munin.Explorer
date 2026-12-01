using Fhi.Munin.Explorer.Blazor;
using Microsoft.JSInterop;

namespace Fhi.Munin.Explorer.Tests;

public class ExplorerInteropRefusalHeldOutTest
{
    // One failed fetch must not switch the module off for the life of the interop;
    // it gives up only after RefusalsBeforeGivingUp refusals (Fhi.Metadata-emsc0.3.29).
    [Fact]
    public async Task TryLoadAsync_WhenTheFirstImportIsRefusedAndTheNextIsServed_ThenTheSecondLoadAnswersTrue()
    {
        var js = new RefusesFirstImportJsRuntime(new CountingModule());
        await using var interop = new ExplorerInterop(js);

        var first = await interop.TryLoadAsync();
        var second = await interop.TryLoadAsync();

        Assert.False(first);
        Assert.True(second);
    }

    private sealed class RefusesFirstImportJsRuntime(IJSObjectReference module) : IJSRuntime
    {
        private int _imports;

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            InvokeAsync<TValue>(identifier, CancellationToken.None, args);

        public ValueTask<TValue> InvokeAsync<TValue>(
            string identifier, CancellationToken cancellationToken, object?[]? args)
        {
            if (identifier != "import")
            {
                return ValueTask.FromResult(default(TValue)!);
            }

            return Interlocked.Increment(ref _imports) == 1
                ? throw new JSException("404")
                : ValueTask.FromResult((TValue)(object)module);
        }
    }
}
