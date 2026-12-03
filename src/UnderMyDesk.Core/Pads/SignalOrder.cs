namespace UnderMyDesk.Core.Pads;

/// <summary>
/// Orders the pads a scan finds by signal strength, strongest first. Single readings jump by a few dB, so the list
/// is sorted again at most every <see cref="SortInterval"/>, and only when a pad is more than <see cref="Margin"/>
/// stronger than one listed above it.
/// </summary>
public sealed class SignalOrder
{
    public static readonly TimeSpan SortInterval = TimeSpan.FromSeconds(2);
    public const int Margin = 6;

    private readonly List<ulong> _order = [];
    private readonly Dictionary<ulong, short> _rssi = [];
    private DateTimeOffset _sortedAt = DateTimeOffset.MinValue;

    /// <summary>The addresses, strongest first.</summary>
    public IReadOnlyList<ulong> Order => _order;

    /// <summary>The strongest pad, once there are two or more to choose from.</summary>
    public ulong? Nearest => _order.Count >= 2 ? _order[0] : null;

    /// <summary>Records a reading in dBm. A new pad goes in at its place right away. Returns true when the order changed.</summary>
    public bool Update(ulong address, short rssi, DateTimeOffset now)
    {
        if (!_rssi.ContainsKey(address))
        {
            _rssi[address] = rssi;
            var index = _order.FindIndex(a => _rssi[a] < rssi);
            _order.Insert(index < 0 ? _order.Count : index, address);
            return true;
        }

        _rssi[address] = rssi;
        if (now - _sortedAt < SortInterval || !ClearlyOutOfOrder())
            return false;
        _sortedAt = now;
        // OrderByDescending is stable, so pads with the same reading keep their places.
        var sorted = _order.OrderByDescending(a => _rssi[a]).ToList();
        if (sorted.SequenceEqual(_order))
            return false;
        _order.Clear();
        _order.AddRange(sorted);
        return true;
    }

    private bool ClearlyOutOfOrder()
    {
        for (var i = 0; i < _order.Count; i++)
        {
            for (var j = i + 1; j < _order.Count; j++)
            {
                if (_rssi[_order[j]] - _rssi[_order[i]] > Margin)
                    return true;
            }
        }
        return false;
    }
}
