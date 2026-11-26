using ADP.Lib.AdpPathfinding;
using ADP.Osrs.Graph;
using ADP.Osrs.Search;

namespace ADP.Osrs.Viewer;

/// <summary>The algorithms the viewer can run. Tab cycles through them.</summary>
internal sealed class AlgorithmRegistry
{
    private readonly List<(string Key, IPathFinder Finder)> _finders;
    private int _current;

    public AlgorithmRegistry(OsrsGraph graph)
    {
        // Adding an algorithm is one line here. The key is the name used by --algorithm.
        this._finders = new List<(string, IPathFinder)>
        {
            ("dijkstra", new DijkstraPathFinder()),
            ("preview", new StraightLinePreview(graph)),
        };
    }

    public IPathFinder Current => this._finders[this._current].Finder;

    public IEnumerable<string> Keys => this._finders.Select(finder => finder.Key);

    public void Next()
    {
        this._current = (this._current + 1) % this._finders.Count;
    }

    /// <summary>Selects an algorithm by its --algorithm key. Returns false when there is no such algorithm.</summary>
    public bool TrySelect(string key)
    {
        int index = this._finders.FindIndex(finder => string.Equals(finder.Key, key, StringComparison.OrdinalIgnoreCase));
        if (index < 0)
        {
            return false;
        }

        this._current = index;
        return true;
    }
}
