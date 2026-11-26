using System.Numerics;
using ADP.Osrs.Collision;
using ADP.Osrs.Search;
using Raylib_cs;

namespace ADP.Osrs.Viewer.Layers;

/// <summary>
/// Shows the progress of a search: discovered tiles bright yellow, settled tiles coloured by distance.
/// Per region-plane there is a pixel buffer and a 64×64 texture, created on the first event in that region.
/// Applying an event is one array write; only textures whose buffer changed are uploaded again.
/// </summary>
internal sealed class SearchOverlay : IDisposable
{
    private const int Alpha = 150;
    private const int BandWidth = 16;
    private const int MaxTexturesCreatedPerFrame = 96;

    private static readonly Color DiscoveredColor = new(255, 235, 59, Alpha);
    private static readonly Color SolidSettledColor = new(0, 200, 230, Alpha);

    private static readonly Color[] BandColors =
    {
        new(0, 200, 230, Alpha),
        new(60, 130, 255, Alpha),
        new(150, 90, 240, Alpha),
        new(235, 70, 190, Alpha),
        new(255, 120, 70, Alpha),
        new(70, 210, 120, Alpha),
    };

    private sealed class Block
    {
        public readonly Color[] Pixels = new Color[TileIndex.TilesPerBlock];
        public Texture2D Texture;
        public bool HasTexture;
        public bool Dirty;
    }

    private readonly TileIndex _index;
    private readonly Block?[] _blocks;
    private readonly List<int> _dirtyBlocks = new();
    private readonly int _tileNodeCount;

    public SearchOverlay(TileIndex index)
    {
        this._index = index;
        this._blocks = new Block?[index.BlockCount];
        this._tileNodeCount = index.TileNodeCount;
    }

    /// <summary>True: settled tiles are coloured in bands of 16 distance units. False: solid cyan.</summary>
    public bool DistanceBands { get; set; } = true;

    /// <summary>Applies replayed events to the pixel buffers and counts them per kind.</summary>
    public void Apply(ReadOnlySpan<SearchEvent> events, ref long settled, ref long discovered)
    {
        bool bands = this.DistanceBands;

        foreach (ref readonly var searchEvent in events)
        {
            bool isSettled = searchEvent.Kind == SearchEvent.Settled;
            if (isSettled)
            {
                settled++;
            }
            else
            {
                discovered++;
            }

            int node = searchEvent.Node;
            if ((uint)node >= (uint)this._tileNodeCount)
            {
                continue; // The teleport hub is not a tile.
            }

            int blockIndex = node >> 12;
            var block = this._blocks[blockIndex] ??= new Block();

            // Pixel row 0 is the north edge: flip the local y.
            int pixel = ((63 - ((node >> 6) & 63)) << 6) | (node & 63);

            block.Pixels[pixel] = !isSettled
                ? DiscoveredColor
                : bands ? BandColors[(int)((uint)searchEvent.Distance / BandWidth % (uint)BandColors.Length)] : SolidSettledColor;

            if (!block.Dirty)
            {
                block.Dirty = true;
                this._dirtyBlocks.Add(blockIndex);
            }
        }
    }

    /// <summary>Recolours everything from the first <paramref name="count"/> events of a log (after toggling the bands).</summary>
    public void Rebuild(SearchEventLog log, long count)
    {
        foreach (var block in this._blocks)
        {
            if (block != null)
            {
                Array.Clear(block.Pixels);
            }
        }

        long ignoredSettled = 0;
        long ignoredDiscovered = 0;
        long position = 0;

        while (position < count)
        {
            var events = log.Read(position, (int)Math.Min(count - position, int.MaxValue));
            if (events.IsEmpty)
            {
                break;
            }

            this.Apply(events, ref ignoredSettled, ref ignoredDiscovered);
            position += events.Length;
        }

        // Blocks that were cleared but got no event still need their texture refreshed.
        for (int blockIndex = 0; blockIndex < this._blocks.Length; blockIndex++)
        {
            var block = this._blocks[blockIndex];
            if (block != null && !block.Dirty)
            {
                block.Dirty = true;
                this._dirtyBlocks.Add(blockIndex);
            }
        }
    }

    /// <summary>Removes the whole overlay.</summary>
    public void Clear()
    {
        for (int blockIndex = 0; blockIndex < this._blocks.Length; blockIndex++)
        {
            var block = this._blocks[blockIndex];
            if (block == null)
            {
                continue;
            }

            if (block.HasTexture)
            {
                Raylib.UnloadTexture(block.Texture);
            }

            this._blocks[blockIndex] = null;
        }

        this._dirtyBlocks.Clear();
    }

    public void Draw(in ViewContext view)
    {
        // Upload only the buffers that changed since the last frame.
        foreach (int blockIndex in this._dirtyBlocks)
        {
            var block = this._blocks[blockIndex];
            if (block == null)
            {
                continue;
            }

            block.Dirty = false;
            if (block.HasTexture)
            {
                Raylib.UpdateTexture(block.Texture, block.Pixels);
            }
        }

        this._dirtyBlocks.Clear();

        int minRegionX = view.MinGameX >> 6;
        int maxRegionX = view.MaxGameX >> 6;
        int minRegionY = view.MinGameY >> 6;
        int maxRegionY = view.MaxGameY >> 6;
        int budget = MaxTexturesCreatedPerFrame;

        var source = new Rectangle(0, 0, 64, 64);

        for (int regionY = minRegionY; regionY <= maxRegionY; regionY++)
        {
            for (int regionX = minRegionX; regionX <= maxRegionX; regionX++)
            {
                int blockIndex = this._index.GetBlock(regionX, regionY, view.Plane);
                if (blockIndex < 0)
                {
                    continue;
                }

                var block = this._blocks[blockIndex];
                if (block == null)
                {
                    continue;
                }

                if (!block.HasTexture)
                {
                    if (budget == 0)
                    {
                        continue;
                    }

                    // A texture made now already contains every event applied so far.
                    budget--;
                    block.Texture = RegionTexture.Create(block.Pixels);
                    block.HasTexture = true;
                }

                Raylib.DrawTexturePro(
                    block.Texture, source, WorldSpace.RegionRect(regionX, regionY), Vector2.Zero, 0f, Color.White);
            }
        }
    }

    public void Dispose()
    {
        this.Clear();
    }
}
