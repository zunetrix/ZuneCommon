using System;

namespace ZuneCommon.Ui.Anim;

/// <summary>
/// Fixed-capacity pool of struct particles: nothing is allocated while an effect runs, and
/// removal swaps the last particle into the freed slot (O(1)). Remove while iterating backwards.
/// </summary>
public sealed class ParticlePool<T> where T : struct {
    private readonly T[] _items;

    public ParticlePool(int capacity) {
        _items = new T[Math.Max(1, capacity)];
    }

    public int Count { get; private set; }
    public int Capacity => _items.Length;

    public ref T this[int index] => ref _items[index];

    /// <summary>Adds the particle unless the pool already holds <paramref name="limit"/> (or its capacity).</summary>
    public bool TryAdd(in T item, int limit = int.MaxValue) {
        if (Count >= Math.Min(limit, _items.Length))
            return false;

        _items[Count++] = item;
        return true;
    }

    /// <summary>Swap-remove: the last particle takes this slot, so iterate backwards.</summary>
    public void RemoveAt(int index) {
        Count--;
        _items[index] = _items[Count];
    }

    public void Clear() => Count = 0;
}
