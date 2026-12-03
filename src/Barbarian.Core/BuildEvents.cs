using System.Diagnostics;

namespace Barbarian.Core;

internal static class BuildEvents
{
    public static void Raise(Action? handlers)
    {
        if (handlers is null)
        {
            return;
        }

        foreach (Action handler in handlers.GetInvocationList())
        {
            Invoke(handler);
        }
    }

    public static void Raise<T>(Action<T>? handlers, T value)
    {
        if (handlers is null)
        {
            return;
        }

        foreach (Action<T> handler in handlers.GetInvocationList())
        {
            Invoke(() => handler(value));
        }
    }

    private static void Invoke(Action action)
    {
        try
        {
            action();
        }
        catch (Exception exception)
        {
            Trace.TraceError(exception.ToString());
        }
    }
}
