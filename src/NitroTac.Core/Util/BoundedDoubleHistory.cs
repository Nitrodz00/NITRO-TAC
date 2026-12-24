using System.Collections;

namespace NitroTac.Core.Util;

/// <summary>
/// Fixed-capacity ring buffer of doubles, safe for cross-thread use. Replaces the plain
/// List&lt;double&gt; CPU/RAM history lists: writes from telemetry worker tasks and reads from the
/// dispatcher can never race, and memory stays bounded (no unbounded growth path at all).
/// </summary>
public sealed class BoundedDoubleHistory : IReadOnlyList<double>
{
    private readonly object _lock = new();
    private readonly double[] _buffer;
    private readonly int _capacity;
    private int _count;
    private int _start; // index of the oldest element

    public BoundedDoubleHistory(int capacity = 60)
    {
        _capacity = Math.Max(2, capacity);
        _buffer = new double[_capacity];
    }

    public int Capacity => _capacity;

    /// <summary>Thread-safe append; when full the oldest sample is overwritten (ring semantics).</summary>
    public void Add(double value)
    {
        lock (_lock)
        {
            var index = _count < _capacity ? (_start + _count) % _capacity : _start;
            _buffer[index] = value;
            if (_count < _capacity) _count++;
            else _start = (index + 1) % _capacity;
        }
    }

    /// <summary>Clears all samples (thread-safe).</summary>
    public void Clear()
    {
        lock (_lock)
        {
            _count = 0;
            _start = 0;
            Array.Clear(_buffer, 0, _buffer.Length);
        }
    }

    /// <summary>Oldest → newest snapshot (safe to hand to UI renderers).</summary>
    public double[] ToArray()
    {
        lock (_lock)
        {
            var snapshot = new double[_count];
            for (int i = 0; i < _count; i++)
                snapshot[i] = _buffer[(_start + i) % _capacity];
            return snapshot;
        }
    }

    public int Count { get { lock (_lock) { return _count; } } }

    public double this[int index]
    {
        get
        {
            lock (_lock)
            {
                if (index < 0 || index >= _count) throw new IndexOutOfRangeException();
                return _buffer[(_start + index) % _capacity];
            }
        }
    }

    IEnumerator<double> IEnumerable<double>.GetEnumerator()
    {
        var snapshot = ToArray();
        foreach (var v in snapshot)
            yield return v;
    }

    IEnumerator IEnumerable.GetEnumerator() => ((IEnumerable<double>)this).GetEnumerator();
}
