using System.Globalization;

namespace Cluenaut.Tray;

/// <summary>
/// The latest things the app told the user, newest first, for the window's Activity page. Kept in memory
/// only, and short: it is a reminder of a notification that came and went, not a record.
/// </summary>
internal sealed class ActivityLog(int capacity = 50)
{
    private readonly object _lock = new();
    private readonly List<string> _entries = [];

    public void Add(string message, DateTimeOffset at)
    {
        lock (_lock)
        {
            _entries.Insert(0, $"{at.ToString("HH:mm:ss", CultureInfo.InvariantCulture)}  {message}");

            if (_entries.Count > capacity)
            {
                _entries.RemoveRange(capacity, _entries.Count - capacity);
            }
        }
    }

    public IReadOnlyList<string> Entries
    {
        get
        {
            lock (_lock)
            {
                return [.. _entries];
            }
        }
    }
}
