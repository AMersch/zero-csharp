// Pictures rotated, scaled and sheared into the Commander X16's bitmap (see Bitmap),
// by the affine helper of the video chip's VERA FX. Only for programs built with
// ./build.sh --cx16; the functions are in cx16/runtime.c, and a program for another
// target that calls them won't link.
//
//   CX16.Affine.SetTile(1, picture);                 // 8x8 pixels, a byte each
//   CX16.Affine.SetMap(0, 0, 1);                     // tile 1 in the map's top left corner
//   CX16.Affine.Source();                            // the map and tiles where SetTile put them
//   CX16.Bitmap.Enable();
//   CX16.Affine.Draw(100, 60, 64, 64, 0, 0, 128, 0, 0, 128);     // twice the size
//
// A map of 128 is 16 KB, which doesn't fit where Map is: give both addresses, for example
// CX16.Affine.Source(128, tileAddress: 0x19000, mapAddress: 0x15000) for 128 tiles.
//
// The source is a square map of 2, 8, 32 or 128 tiles each way, a byte for each
// place (the tile's number, 0-255), and up to 256 tiles of 8 by 8 pixels with 8 bits
// each; so the source is a picture of 16 to 1024 pixels each way, put together from
// tiles. For each pixel drawn the position in the source moves on by (du, dv), and
// for each row by (uRow, vRow), all in 256ths of a source pixel: (256, 0, 0, 256)
// copies; (128, 0, 0, 128) draws twice as large; for a rotation by an angle
// (CX16.Sin and Cos give 32767 for 1), du = Cos >> 7, dv = Sin >> 7, uRow = -dv and
// vRow = du. Outside the map the source repeats, or, with clip, shows tile 0.
//
// Without VERA FX the same pixels are worked out in software, many times slower.

using System;
using System.Runtime.InteropServices;

public static partial class CX16
{
    public static class Affine
    {
        /// <summary>Where SetTile and SetMap put the tiles (16 KB for 256 of them) and the map, unless told otherwise: in the part of the video memory the sprites' own addresses use.</summary>
        public const int Tiles = 0x15000, Map = 0x19000;

        [DllImport("libc")] static safe extern int cx16_texture(int tiles, int map, int size, int clip);
        [DllImport("libc")] static safe extern void cx16_affine(int x, int y, int width, int height, int u, int v, int du, int dv, int uRow, int vRow, int transparent);
        [DllImport("libc")] static unsafe extern void cx16_affine_columns(int x, int y, int height, byte* first, byte* second, ushort* across, ushort* start, ushort* step, int count, int above, int below);
        [DllImport("libc")] static safe extern void cx16_vpoke(int address, int value);
        [DllImport("libc")] static unsafe extern void cx16_vcopy(int address, byte* source, int count);

        const int TextScreen = 0x1B000;

        static int s_size = 8, s_tiles = Tiles, s_map = Map;

        /// <summary>
        /// Says what to draw from: a map of size by size tiles (2, 8, 32 or 128) and the tiles' pictures, at addresses
        /// of the video memory that are multiples of 2048. clip: outside the map show tile 0 instead of the map
        /// again. Returns false, and changes nothing, for a size or an address that isn't allowed, or a map that
        /// would reach into the text screen ($1B000 up). The tiles' pictures and the map are for the program to keep apart. SetTile and SetMap write where this says.
        /// </summary>
        public static bool Source(int size = 8, int tileAddress = Tiles, int mapAddress = Map, bool clip = false)
        {
            if (mapAddress < 0 || mapAddress > TextScreen - size * size || cx16_texture(tileAddress, mapAddress, size, clip ? 1 : 0) == 0)
                return false;
            s_size = size;
            s_tiles = tileAddress;
            s_map = mapAddress;
            return true;
        }

        /// <summary>Sets the picture of tile 0-255: 64 bytes, 8 rows of 8 pixels, a color of the palette each. False for a tile that would reach into the text screen.</summary>
        public static bool SetTile(int index, ReadOnlySpan<byte> pixels)
        {
            if ((uint)index > 255 || pixels.Length != 64 || s_tiles + index * 64 + 64 > TextScreen)
                return false;
            unsafe
            {
                // SAFETY: the pointer and length are the span's own; the address was checked.
                fixed (byte* p = pixels)
                    cx16_vcopy(s_tiles + index * 64, p, 64);
            }
            return true;
        }

        /// <summary>Puts a tile at a column and row of the map.</summary>
        public static bool SetMap(int column, int row, int tile)
        {
            if ((uint)column >= (uint)s_size || (uint)row >= (uint)s_size || (uint)tile > 255)
                return false;
            cx16_vpoke(s_map + row * s_size + column, tile);
            return true;
        }

        /// <summary>
        /// Draws a rectangle of the bitmap from the source: the pixel at (x, y) is the source's at (u, v), the next
        /// one along the row at (u + du, v + dv), the one below at (u + uRow, v + vRow), all in 256ths of a source
        /// pixel (so u = 8 * 256 is the ninth column). What is outside the bitmap is cut off. With transparent,
        /// source pixels of color 0 leave the picture as it was. Does nothing outside the bitmap's screen mode, or
        /// before Source has been called.
        /// </summary>
        public static void Draw(int x, int y, int width, int height, int u, int v, int du, int dv, int uRow, int vRow, bool transparent = false)
            => cx16_affine(x, y, width, height, u, v, du, dv, uRow, vRow, transparent ? 1 : 0);

        /// <summary>
        /// Draws a picture of columns with textured middles, as a raycaster does: column x + i, from row y on, is
        /// the color `above` down to row first[i], then the source's column across[i] (in pixels) from the place
        /// start[i] in it, step[i] further each row (both in 256ths of a pixel, step up to 16383), to row second[i],
        /// and `below` from there to `height` rows; first and second count from y. As many columns as the shortest
        /// span has. Rows may reach past the picture's 240, up to 256, for a second picture further down (see
        /// CX16.Bitmap.Show). The source is the one Source set, as for Draw. One call for the whole picture is far
        /// faster than one a column. What is outside the screen's width is cut off. A column starts in the source's first 256 rows at most (start[i] is a ushort: 0 to 255.99 pixels).
        /// </summary>
        public static void Columns(int x, int y, int height, ReadOnlySpan<byte> first, ReadOnlySpan<byte> second,
            ReadOnlySpan<ushort> across, ReadOnlySpan<ushort> start, ReadOnlySpan<ushort> step, int above, int below)
        {
            int count = Math.Min(Math.Min(first.Length, second.Length), Math.Min(across.Length, Math.Min(start.Length, step.Length)));
            unsafe
            {
                // SAFETY: the runtime reads count elements of each span, none of which is shorter.
                fixed (byte* f = first)
                fixed (byte* s = second)
                fixed (ushort* a = across)
                fixed (ushort* b = start)
                fixed (ushort* c = step)
                    cx16_affine_columns(x, y, height, f, s, a, b, c, count, above, below);
            }
        }
    }
}
