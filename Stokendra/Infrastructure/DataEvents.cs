using System;
using System.Collections.Generic;
using System.Reflection;
using Stokendra.ViewModels;

namespace Stokendra.Infrastructure;

/// <summary>
/// Domain categories for data change notifications across ViewModels.
/// </summary>
public enum DataDomain
{
    StockCards,
    Movements,
    Departments,
    Users,
    Notes,
    Services
}

/// <summary>
/// Lightweight, decoupled in-memory event bus for coordinating cache invalidation
/// across ViewModels without tight couplings or memory leaks.
/// </summary>
public static class DataEvents
{
    private sealed class WeakViewModelSubscription(ViewModelBase target, MethodInfo method)
    {
        public WeakReference<ViewModelBase> TargetRef { get; } = new(target);
        public MethodInfo Method { get; } = method;
    }

    private static readonly object SyncLock = new();
    private static readonly List<Action<DataDomain>> StrongHandlers = new();
    private static readonly List<WeakViewModelSubscription> WeakVmHandlers = new();

    public static event Action<DataDomain>? DataChanged
    {
        add
        {
            if (value == null) return;
            lock (SyncLock)
            {
                if (value.Target is ViewModelBase vm)
                {
                    WeakVmHandlers.RemoveAll(w => !w.TargetRef.TryGetTarget(out _));
                    WeakVmHandlers.Add(new WeakViewModelSubscription(vm, value.Method));
                }
                else
                {
                    StrongHandlers.Add(value);
                }
            }
        }
        remove
        {
            if (value == null) return;
            lock (SyncLock)
            {
                if (value.Target is ViewModelBase vm)
                {
                    for (int i = WeakVmHandlers.Count - 1; i >= 0; i--)
                    {
                        if (!WeakVmHandlers[i].TargetRef.TryGetTarget(out var existing))
                        {
                            WeakVmHandlers.RemoveAt(i);
                        }
                        else if (ReferenceEquals(existing, vm) && WeakVmHandlers[i].Method == value.Method)
                        {
                            WeakVmHandlers.RemoveAt(i);
                            break;
                        }
                    }
                }
                else
                {
                    StrongHandlers.Remove(value);
                }
            }
        }
    }

    /// <summary>
    /// Broadcasts a data mutation event to invalidate relevant ViewModel caches.
    /// Automatically prunes collected ViewModel instances.
    /// </summary>
    public static void NotifyChanged(DataDomain domain)
    {
        Action<DataDomain>[] strongSnapshot;
        List<(ViewModelBase Target, MethodInfo Method)> weakSnapshot;

        lock (SyncLock)
        {
            strongSnapshot = StrongHandlers.ToArray();
            weakSnapshot = new List<(ViewModelBase, MethodInfo)>(WeakVmHandlers.Count);
            for (int i = WeakVmHandlers.Count - 1; i >= 0; i--)
            {
                if (WeakVmHandlers[i].TargetRef.TryGetTarget(out var target))
                {
                    weakSnapshot.Add((target, WeakVmHandlers[i].Method));
                }
                else
                {
                    WeakVmHandlers.RemoveAt(i);
                }
            }
        }

        foreach (var handler in strongSnapshot)
        {
            try
            {
                handler(domain);
            }
            catch (Exception ex)
            {
                AppLogger.LogError($"DataEvents: Error notifying change for {domain}", ex);
            }
        }

        var args = new object[] { domain };
        foreach (var (target, method) in weakSnapshot)
        {
            try
            {
                method.Invoke(target, args);
            }
            catch (Exception ex)
            {
                AppLogger.LogError($"DataEvents: Error notifying ViewModel change for {domain}", ex);
            }
        }
    }
}
