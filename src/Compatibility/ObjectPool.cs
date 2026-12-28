// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Linq;

namespace UnityEngine.Pool;

public interface IObjectPool<T> where T : class
{
    int CountInactive { get; }
    T Get();
    void Release(T value);
    void Clear();
}

public sealed class ObjectPool<T> : IObjectPool<T>, IDisposable where T : class
{
    readonly Stack<T> pool;
    readonly Func<T> create;
    readonly Action<T> onGet, onRelease, onDestroy;
    readonly bool check;
    readonly int limit;
    public int CountAll { get; private set; }
    public int CountInactive => pool.Count;
    public int CountActive => CountAll - CountInactive;

    public ObjectPool(Func<T> createFunc, Action<T> actionOnGet = null, Action<T> actionOnRelease = null,
        Action<T> actionOnDestroy = null, bool collectionCheck = true, int defaultCapacity = 10, int maxSize = 10000)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxSize);
        pool = new(defaultCapacity);
        create = createFunc ?? throw new ArgumentNullException(nameof(createFunc));
        (onGet, onRelease, onDestroy) = (actionOnGet, actionOnRelease, actionOnDestroy);
        (check, limit) = (collectionCheck, maxSize);
    }

    public T Get()
    {
        if (!pool.TryPop(out var item))
        {
            item = create();
            CountAll++;
        }
        onGet?.Invoke(item);
        return item;
    }

    public void Release(T value)
    {
        if (check && pool.Any(other => ReferenceEquals(value, other)))
            throw new InvalidOperationException("Object already returned to pool.");
        onRelease?.Invoke(value);
        if (pool.Count < limit) pool.Push(value);
        else
        {
            CountAll--;
            onDestroy?.Invoke(value);
        }
    }

    public void Clear()
    {
        while (pool.TryPop(out var item))
        {
            CountAll--;
            onDestroy?.Invoke(item);
        }
    }

    public void Dispose() => Clear();
}
