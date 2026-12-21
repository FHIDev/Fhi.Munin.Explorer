using System.Collections.Concurrent;
using System.Reflection;
using Bunit.Rendering;
using Fhi.Munin.Explorer.Blazor;

namespace Fhi.Munin.Explorer.Tests;

// PROBE ONLY (Fhi.Metadata-eeuey.171, never merged): every MeSH test 20 times in one run, and on a lost handler the
// renders asked for just before it, with the code that asked.
public class MeshFlakeProbeTest
{
    private static readonly Type[] Classes =
    [
        typeof(MeshSearchTest), typeof(MeshPickerUntickHeldOutTest), typeof(MeshHitCountCutHeldOutTest),
        typeof(MeshSearchButtonNameHeldOutTest), typeof(MeshStatusAnnouncesHeldOutTest),
    ];

    public static TheoryData<string> Cases()
    {
        var data = new TheoryData<string>();
        foreach (var type in Classes)
        {
            foreach (var method in type.GetMethods().Where(m => m.GetCustomAttribute<FactAttribute>() is { Skip: null } && m.GetParameters().Length == 0
                && m.GetCustomAttribute<TheoryAttribute>() is null))
            {
                data.Add($"{type.Name}.{method.Name}");
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task Probe(string name)
    {
        var type = Classes.Single(t => name.StartsWith(t.Name + ".", StringComparison.Ordinal));
        var method = type.GetMethod(name[(type.Name.Length + 1)..])!;
        var failures = new List<string>();
        for (var run = 0; run < 20; run++)
        {
            var log = new ConcurrentQueue<string>();
            VariableSearch.RenderProbe.Value = stack => log.Enqueue(
                $"{DateTime.UtcNow:HH:mm:ss.ffff} t{Environment.CurrentManagedThreadId}: " + string.Join(" < ", stack.Split('\n')
                    .Select(line => line.Trim())
                    .Where(line => line.Contains("Fhi.Munin.Explorer", StringComparison.Ordinal) && !line.Contains("ShouldRender", StringComparison.Ordinal))
                    .Select(line => line.Replace("at Fhi.Munin.Explorer.", "", StringComparison.Ordinal).Split(" in ")[0])
                    .Take(4)));
            var instance = (IDisposable)Activator.CreateInstance(type)!;
            try
            {
                if (method.Invoke(instance, null) is Task task)
                {
                    await task;
                }
            }
            catch (Exception ex) when (Unwrap(ex) is UnknownEventHandlerIdException lost)
            {
                var stamp = DateTime.UtcNow;
                failures.Add($"run {run}: {lost.Message.Split('\n')[0]} at {stamp:HH:mm:ss.ffff}\n  renders before it (last 5):\n    "
                    + string.Join("\n    ", log.TakeLast(5)) + "\n  test frame: " + string.Join(" < ", (lost.StackTrace ?? "").Split('\n')
                        .Where(l => l.Contains("Fhi.Munin.Explorer.Tests", StringComparison.Ordinal)).Select(l => l.Trim()).Take(2)));
            }
            finally
            {
                VariableSearch.RenderProbe.Value = null;
                instance.Dispose();
            }
        }

        Assert.True(failures.Count == 0, $"{name}: {failures.Count}/20 lost a handler\n" + string.Join("\n", failures));
    }

    private static Exception Unwrap(Exception ex) =>
        ex is TargetInvocationException { InnerException: { } inner } ? Unwrap(inner) : ex is AggregateException { InnerException: { } agg } ? Unwrap(agg) : ex;
}
