using System.Collections.Concurrent;

namespace OpenCraft.Core.Workspace;

/// <summary>
/// Centralized resource governor protecting RAM, disk cache, and CPU/bandwidth across
/// 4K Video, Photo, Audio, Composer, and Remote Companion workspaces.
/// Prevents simultaneous heavy module overload via active-workspace isolation and LRU caps.
/// </summary>
public sealed class StudioResourceGovernor
{
    public static StudioResourceGovernor Shared { get; } = new();

    private readonly object _lock = new();
    private readonly List<Action<string>> _moduleReleasers = [];

    /// <summary>When enabled (default), switching workspaces frees idle module buffers automatically.</summary>
    public bool SingleActiveHeavyModuleMode { get; set; } = true;

    /// <summary>Soft RAM budget for media/thumbnail caches in megabytes (256..4096 MB).</summary>
    public int MaxCacheRamMb { get; set; } = 1024;

    /// <summary>Hard disk cap for temporary/proxy/audio render cache folders in megabytes.</summary>
    public int MaxDiskCacheMb { get; set; } = 512;

    /// <summary>Hard cap on decoded thumbnails kept in UI RAM simultaneously.</summary>
    public int MaxUiThumbnailsInRam { get; set; } = 240;

    /// <summary>Tracks current active workspace name for telemetry and isolation.</summary>
    public string ActiveWorkspaceName { get; private set; } = "Welcome";

    public void RegisterModuleReleaser(Action<string> releaseCallback)
    {
        lock (_lock)
            _moduleReleasers.Add(releaseCallback);
    }

    public void NotifyWorkspaceActivated(string workspaceName)
    {
        ActiveWorkspaceName = workspaceName;
        if (!SingleActiveHeavyModuleMode) return;

        Action<string>[] snapshot;
        lock (_lock) snapshot = [.. _moduleReleasers];
        foreach (var cb in snapshot)
        {
            try { cb(workspaceName); } catch { }
        }
    }

    public void ForceTrimMemory(bool aggressiveGc = false)
    {
        Action<string>[] snapshot;
        lock (_lock) snapshot = [.. _moduleReleasers];
        foreach (var cb in snapshot)
        {
            try { cb("__TRIM_ALL__"); } catch { }
        }

        if (aggressiveGc)
        {
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Optimized, blocking: false);
        }
    }

    public ResourceSnapshot GetSnapshot()
    {
        long workingSetBytes = Environment.WorkingSet;
        long managedBytes = GC.GetTotalMemory(false);
        double ramMb = workingSetBytes / (1024.0 * 1024.0);
        double managedMb = managedBytes / (1024.0 * 1024.0);
        bool highPressure = ramMb > MaxCacheRamMb * 1.15;
        return new ResourceSnapshot(
            WorkingSetMb: Math.Round(ramMb, 1),
            ManagedMb: Math.Round(managedMb, 1),
            BudgetMb: MaxCacheRamMb,
            IsHighPressure: highPressure,
            EcoMode: SingleActiveHeavyModuleMode,
            ActiveWorkspace: ActiveWorkspaceName);
    }

    /// <summary>
    /// Enforces an LRU byte budget on a cache directory (oldest LastWriteTimeUtc deleted first).
    /// Returns number of bytes freed.
    /// </summary>
    public static long EnforceDiskCacheLimit(string directory, long maxBytes)
    {
        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory) || maxBytes <= 0)
            return 0;

        try
        {
            var files = new DirectoryInfo(directory)
                .EnumerateFiles("*", SearchOption.AllDirectories)
                .OrderBy(f => f.LastWriteTimeUtc)
                .ToList();

            long total = files.Sum(f => f.Length);
            long freed = 0;
            foreach (var f in files)
            {
                if (total <= maxBytes) break;
                try
                {
                    long len = f.Length;
                    f.Delete();
                    total -= len;
                    freed += len;
                }
                catch
                {
                    // File currently in use — skip safely.
                }
            }
            return freed;
        }
        catch
        {
            return 0;
        }
    }
}

public readonly record struct ResourceSnapshot(
    double WorkingSetMb,
    double ManagedMb,
    int BudgetMb,
    bool IsHighPressure,
    bool EcoMode,
    string ActiveWorkspace);

/// <summary>
/// Thread-safe bounded LRU cache with automatic disposal of evicted IDisposable values (SKBitmap, SKImage, etc.).
/// </summary>
public sealed class BoundedLruCache<TKey, TValue> : IDisposable where TKey : notnull
{
    private readonly int _capacity;
    private readonly object _lock = new();
    private readonly Dictionary<TKey, LinkedListNode<(TKey Key, TValue Value)>> _map;
    private readonly LinkedList<(TKey Key, TValue Value)> _list = new();

    public BoundedLruCache(int capacity, IEqualityComparer<TKey>? comparer = null)
    {
        _capacity = Math.Max(4, capacity);
        _map = new Dictionary<TKey, LinkedListNode<(TKey, TValue)>>(_capacity, comparer);
    }

    public int Count
    {
        get { lock (_lock) return _map.Count; }
    }

    public bool TryGet(TKey key, out TValue value)
    {
        lock (_lock)
        {
            if (_map.TryGetValue(key, out var node))
            {
                _list.Remove(node);
                _list.AddFirst(node);
                value = node.Value.Value;
                return true;
            }
        }
        value = default!;
        return false;
    }

    public void Set(TKey key, TValue value)
    {
        IDisposable? toDispose = null;
        lock (_lock)
        {
            if (_map.TryGetValue(key, out var existing))
            {
                if (!ReferenceEquals(existing.Value.Value, value))
                    toDispose = existing.Value.Value as IDisposable;
                _list.Remove(existing);
                existing.Value = (key, value);
                _list.AddFirst(existing);
            }
            else
            {
                if (_map.Count >= _capacity && _list.Last is { } last)
                {
                    _map.Remove(last.Value.Key);
                    toDispose = last.Value.Value as IDisposable;
                    _list.RemoveLast();
                }
                var node = new LinkedListNode<(TKey, TValue)>((key, value));
                _list.AddFirst(node);
                _map[key] = node;
            }
        }
        try { toDispose?.Dispose(); } catch { }
    }

    public void Clear()
    {
        List<IDisposable> disposables = [];
        lock (_lock)
        {
            foreach (var item in _list)
            {
                if (item.Value is IDisposable d) disposables.Add(d);
            }
            _list.Clear();
            _map.Clear();
        }
        foreach (var d in disposables)
        {
            try { d.Dispose(); } catch { }
        }
    }

    public void Dispose() => Clear();
}
