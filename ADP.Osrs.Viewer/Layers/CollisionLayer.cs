using System.Numerics;
using ADP.Osrs.Collision;
using Raylib_cs;

namespace ADP.Osrs.Viewer.Layers;

/// <summary>
/// The bottom layer: walkable tiles light beige, blocked tiles dark grey. One 64×64 texture per region-plane,
/// created the first time that region is on screen. It stays visible wherever the map tiles have not loaded yet.
/// </summary>
internal sealed class CollisionLayer : IDisposable
{
    private const int MaxTexturesCreatedPerFrame = 96;

    private static readonly Color Walkable = new(222, 208, 170, 255);
    private static readonly Color Blocked = new(58, 58, 62, 255);

    private readonly CollisionMap _collision;
    private readonly TileIndex _index;
    private readonly Texture2D[] _textures;
    private readonly bool[] _created;
    private readonly Color[] _scratch = new Color[TileIndex.TilesPerBlock];

    public CollisionLayer(CollisionMap collision, TileIndex index)
    {
        this._collision = collision;
        this._index = index;
        this._textures = new Texture2D[index.BlockCount];
        this._created = new bool[index.BlockCount];
    }

    public void Draw(in ViewContext view)
    {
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
                int block = this._index.GetBlock(regionX, regionY, view.Plane);
                if (block < 0)
                {
                    continue;
                }

                if (!this._created[block])
                {
                    if (budget == 0)
                    {
                        continue;
                    }

                    budget--;
                    this._textures[block] = this.CreateTexture(regionX, regionY, view.Plane);
                    this._created[block] = true;
                }

                Raylib.DrawTexturePro(
                    this._textures[block], source, WorldSpace.RegionRect(regionX, regionY), Vector2.Zero, 0f, Color.White);
            }
        }
    }

    public void Dispose()
    {
        for (int block = 0; block < this._textures.Length; block++)
        {
            if (this._created[block])
            {
                Raylib.UnloadTexture(this._textures[block]);
                this._created[block] = false;
            }
        }
    }

    private Texture2D CreateTexture(int regionX, int regionY, int plane)
    {
        int baseX = regionX << 6;
        int baseY = regionY << 6;

        // Pixel row 0 is the north edge of the region.
        for (int row = 0; row < 64; row++)
        {
            int y = baseY + 63 - row;
            for (int column = 0; column < 64; column++)
            {
                this._scratch[(row << 6) | column] = this._collision.IsWalkable(baseX + column, y, plane) ? Walkable : Blocked;
            }
        }

        return RegionTexture.Create(this._scratch);
    }
}

/// <summary>Creates the 64×64 point-filtered textures that the region layers use.</summary>
internal static class RegionTexture
{
    public static unsafe Texture2D Create(Color[] pixels)
    {
        Texture2D texture;

        fixed (Color* data = pixels)
        {
            var image = new Image
            {
                Data = data,
                Width = 64,
                Height = 64,
                Mipmaps = 1,
                Format = PixelFormat.UncompressedR8G8B8A8,
            };

            texture = Raylib.LoadTextureFromImage(image);
        }

        Raylib.SetTextureFilter(texture, TextureFilter.Point);
        Raylib.SetTextureWrap(texture, TextureWrap.Clamp);
        return texture;
    }
}
