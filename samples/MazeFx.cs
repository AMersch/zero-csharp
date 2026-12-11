// Example and test: Maze.cs's walk with textured walls of brick, drawn with the
// affine helper of the video chip's VERA FX (see Affine). Any key ends it.
//
// 80 rays, a column of pixels each; the picture is 80 by 120 pixels, which the
// video chip shows over the whole screen. CX16.Affine.Columns draws them all at once,
// the chip reading each wall's pixels from the texture as it goes down. Two
// pictures, at row 0 and row 128 of the video memory, take turns: one is drawn
// while the other is shown (CX16.Bitmap.Show). A chip without FX draws the same,
// many times slower.
//
// The checks try CX16.Affine.Columns, with the chip's helper and without, and the view
// (Maze.cs checks the walk). Exit code = number of failed checks.
// Build: ./build.sh --cx16 MazeFx    Run: ./run.sh --cx16 --window MazeFx

using System;
using System.Runtime.CompilerServices;

namespace MazeFxSample;

public static class Program
{
    const int Rays = 80, ViewHeight = 120, SecondPage = 128;
    const int Ceiling = 6, Floor = 11;                  // blue, dark gray

    // '#' is a wall. The walk needs walls all round the edge.
    static readonly string[] s_rows = new string[]
    {
        "################",
        "#.....#.#.....##",
        "###.#.#.#.#.####",
        "#...#.#...#...##",
        "###.#.###.###.##",
        "#...#...#...#.##",
        "#.#.###.###.#.##",
        "#.#...#.......##",
        "#.#.#####.#.#.##",
        "#.....#.......##",
        "#.#.#.#.#####.##",
        "#...#.#.......##",
        "#.###.#.#.###.##",
        "#...#.....#...##",
        "################",
        "################",
    };

    static readonly byte[] s_map = new byte[256];       // 1 is a wall
    static readonly short[] s_cos = new short[1024];    // 256 is 1
    static readonly ushort[] s_delta = new ushort[1024];    // a ray's length from one grid line to the next
    static readonly ushort[] s_full = new ushort[768];  // a wall's height at a distance, uncut
    static readonly ushort[] s_step = new ushort[768];  // and the texture's step for a row of it, in 256ths

    static int s_cell, s_way, s_progress, s_turn, s_angle;
    static ushort s_random = 1;

    // The picture to draw, as CX16.Affine.Columns wants it.
    static readonly byte[] s_first = new byte[Rays];
    static readonly byte[] s_second = new byte[Rays];
    static readonly ushort[] s_across = new ushort[Rays];
    static readonly ushort[] s_start = new ushort[Rays];
    static readonly ushort[] s_move = new ushort[Rays];
    static int s_page;          // the row the shown picture starts at

    static int s_checks, s_failures;
    static string s_firstFailure;
    static string s_how = "";   // how the columns are drawn, for the first failure's name

    static void Check(string name, bool ok)
    {
        s_checks++;
        if (!ok && s_failures++ == 0)
            s_firstFailure = name + s_how;     // only then: nothing frees a string
    }

    // ---- the tables and the texture ---------------------------------------------------

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Prepare()
    {
        for (int cell = 0; cell < 256; cell++)
            s_map[cell] = (byte)(s_rows[cell / 16][cell % 16] == '#' ? 1 : 0);
        for (int a = 0; a < 1024; a++)
        {
            int low = CX16.Cos(a >> 2), high = CX16.Cos((a >> 2) + 1);
            int cos = (low + (high - low) * (a & 3) / 4 + 64) >> 7;
            s_cos[a] = (short)cos;
            int size = cos < 0 ? -cos : cos;
            s_delta[a] = (ushort)(size < 9 ? 8000 : 65536 / size);
        }
        // A wall one square high and one away takes 0.9 of the view; the texture is
        // 64 texels high.
        for (int i = 0; i < 768; i++)
        {
            s_full[i] = (ushort)(6912 / (2 * i + 1));
            s_step[i] = (ushort)((2 * i + 1) * 16384 / 6912);
        }
    }

    // Bricks of 32 by 16 texels in a wall of 64 by 64, light and dark.
    static int Brick(int x, int y, bool dark)
    {
        int shifted = (x + (((y >> 4) & 1) << 4)) & 31;
        if ((y & 15) >= 14 || shifted < 2)
            return dark ? 12 : 15;                      // mortar
        bool speck = ((x * 7 + y * 13) & 31) < 3;
        return dark ? (speck ? 2 : 9) : (speck ? 10 : 8);
    }

    // The texture's source for Affine: a map of 32 by 32 tiles, the light wall in its
    // first 8 columns and the dark one in the next 8.
    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Texture()
    {
        byte[] pixels = new byte[64];
        CX16.Affine.Source(32);
        for (int tile = 0; tile < 128; tile++)
        {
            int left = (tile & 7) * 8, up = ((tile >> 3) & 7) * 8;
            for (int i = 0; i < 64; i++)
                pixels[i] = (byte)Brick(left + (i & 7), up + (i >> 3), tile >= 64);
            CX16.Affine.SetTile(tile, pixels);
        }
        for (int row = 0; row < 32; row++)
            for (int column = 0; column < 32; column++)
                CX16.Affine.SetMap(column, row, column < 16 ? (column >> 3) * 64 + (row & 7) * 8 + (column & 7) : 0);
    }

    // ---- the walk, as in Maze.cs ------------------------------------------------------

    static int Random(int below)
    {
        s_random ^= (ushort)(s_random << 7);
        s_random ^= (ushort)(s_random >> 9);
        s_random ^= (ushort)(s_random << 8);
        return s_random % below;
    }

    static int Next(int cell, int way) => cell + (way == 0 ? 1 : way == 1 ? 16 : way == 2 ? -1 : -16);

    static bool Open(int cell, int way) => s_map[Next(cell, way)] == 0;

    static void Start(int cell, int seed)
    {
        s_random = (ushort)(seed == 0 ? 1 : seed);
        s_cell = cell;
        s_way = 0;
        while (!Open(cell, s_way))
            s_way++;
        s_angle = s_way * 256;
        s_progress = 0;
        s_turn = 0;
    }

    // In the middle of a square: on to which one? Any open way but back; back only
    // where there is no other.
    static void Decide()
    {
        int back = (s_way + 2) & 3;
        int count = 0;
        for (int way = 0; way < 4; way++)
            if (way != back && Open(s_cell, way))
                count++;
        int chosen = back;
        if (count > 0)
        {
            int pick = Random(count);
            for (int way = 0; way < 4; way++)
                if (way != back && Open(s_cell, way) && pick-- == 0)
                    chosen = way;
        }
        int quarters = (chosen - s_way) & 3;
        s_turn = quarters == 1 ? 256 : quarters == 3 ? -256 : quarters == 2 ? 512 : 0;
        s_way = chosen;
    }

    // Walks or turns by units of 256ths of a square; a turn goes at twice that.
    // Returns true on arriving in a square.
    [MethodImpl(MethodImplOptions.NoInlining)]
    static bool Advance(int units)
    {
        if (s_turn != 0)
        {
            int step = Math.Min(units * 2, s_turn < 0 ? -s_turn : s_turn);
            if (s_turn < 0)
                step = -step;
            s_angle = (s_angle + step) & 1023;
            s_turn -= step;
            return false;
        }
        s_progress += units;
        if (s_progress < 256)
            return false;
        s_progress = 0;
        s_cell = Next(s_cell, s_way);
        Decide();
        return true;
    }

    // ---- the view ---------------------------------------------------------------------

    // As Maze.cs casts them, 80 rays, and for each also where along the wall it hit.
    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Cast()
    {
        int along = s_turn != 0 ? 0 : s_progress;
        int x = (s_cell & 15) * 256 + 128 + (s_way == 0 ? along : s_way == 2 ? -along : 0);
        int y = (s_cell >> 4) * 256 + 128 + (s_way == 1 ? along : s_way == 3 ? -along : 0);
        byte start = (byte)((y >> 8) * 16 + (x >> 8));
        short west = (short)(x & 255), east = (short)(256 - west);
        short north = (short)(y & 255), south = (short)(256 - north);

        byte[] map = s_map;
        short[] cos = s_cos;
        ushort[] delta = s_delta;
        int a = (s_angle - Rays) & 1023;
        // Looking along the grid, the side that walls seen head on have; 2 while turning.
        byte facing = (s_angle & 255) != 0 ? (byte)2 : (byte)((s_angle >> 8) & 1);
        ushort eyeX = (ushort)x, eyeY = (ushort)y;
        for (int column = 0; column < Rays; column++)
        {
            int b = (a - 256) & 1023;
            ushort dx = delta[a], dy = delta[b];
            byte stepX = 1, stepY = 16;
            short fx = east, fy = south;
            if (cos[a] < 0)
            {
                stepX = 255;
                fx = west;
            }
            if (cos[b] < 0)
            {
                stepY = 240;
                fy = north;
            }
            ushort sx = (ushort)(CX16.Multiply(fx, (short)dx) >> 8);
            ushort sy = (ushort)(CX16.Multiply(fy, (short)dy) >> 8);
            byte cell = start;
            ushort distance;
            byte side;
            while (true)
            {
                if (sx < sy)
                {
                    cell += stepX;
                    if (map[cell] != 0)
                    {
                        distance = sx;
                        side = 0;
                        break;
                    }
                    sx += dx;
                }
                else
                {
                    cell += stepY;
                    if (map[cell] != 0)
                    {
                        distance = sy;
                        side = 1;
                        break;
                    }
                    sy += dy;
                }
            }
            // Where along the wall the ray hit it.
            int hit = side == 0 ? y + (CX16.Multiply((short)distance, cos[b]) >> 8)
                : x + (CX16.Multiply((short)distance, cos[a]) >> 8);
            // The distance straight ahead. For a wall seen head on it is just how far
            // its grid line is: exact, where rounded numbers would make the wall step.
            int ahead;
            if (side == facing)
            {
                short line = side == 0
                    ? (short)((ushort)(((cell & 15) + (stepX == 1 ? 0 : 1)) << 8) - eyeX)
                    : (short)((ushort)(((cell >> 4) + (stepY == 16 ? 0 : 1)) << 8) - eyeY);
                ahead = (ushort)(line < 0 ? -line : line) >> 3;
            }
            else
                ahead = CX16.Multiply((short)distance, cos[(column * 2 - Rays) & 1023]) >> 11;
            if (ahead > 767)
                ahead = 767;
            // The column of the picture: where the wall begins and ends in it, which
            // column of the texture it shows (the dark bricks are 64 further on),
            // where in it the top row is and how far each row goes on. A wall taller
            // than the view begins above it.
            ushort full = s_full[ahead], step = s_step[ahead];
            byte height = full > ViewHeight ? (byte)ViewHeight : (byte)full;
            byte top = (byte)((byte)(ViewHeight - height) >> 1);
            s_first[column] = top;
            s_second[column] = (byte)(top + height);
            s_across[column] = (ushort)((byte)((byte)hit >> 2) + (side == 0 ? 0 : 64));
            // The wall's middle (32 texels) less 60 rows of steps, if it is cut.
            s_start[column] = full > ViewHeight ? (ushort)(8192 - (step << 6) + (step << 2)) : (ushort)0;
            s_move[column] = step;
            a = (a + 2) & 1023;
        }
    }

    // The picture's columns into a page, which starts at row `page`.
    static void Paint(int page) =>
        CX16.Affine.Columns(0, page, ViewHeight, s_first, s_second, s_across, s_start, s_move, Ceiling, Floor);

    // Into the hidden page, which is then shown.
    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Draw()
    {
        s_page ^= SecondPage;
        Paint(s_page);
        CX16.Bitmap.Show(s_page);
    }

    static int s_video;         // which layers were on, before

    // 80 by 120 pixels over the whole screen, and no text in front.
    static void ShowView()
    {
        CX16.Poke(0x9F25, 0);
        s_video = CX16.Peek(0x9F29);
        CX16.Bitmap.Enable();
        CX16.Bitmap.Clear(0);
        CX16.Poke(0x9F2A, 16);                          // an eighth of 640 across
        CX16.Poke(0x9F2B, 32);                          // a quarter of 480 down
        CX16.Poke(0x9F29, CX16.Peek(0x9F29) & ~0x20);   // the text's layer off
    }

    // ---- the checks -------------------------------------------------------------------

    static int Pixel(int x, int row) => CX16.VPeek(row * 320 + x);

    // The pixels of a column from `row` on are the texture's: tile 1's pixel (x, y)
    // is 64 + 8y + x. across, start and step as CX16.Affine.Columns has them.
    static bool Textured(int x, int row, int rows, int across, int start, int step)
    {
        for (int i = 0; i < rows; i++)
            if (Pixel(x, row + i) != 64 + (((start + i * step) >> 8) & 7) * 8 + (across & 7))
                return false;
        return true;
    }

    static bool Plain(int x, int row, int rows, int color)
    {
        for (int i = 0; i < rows; i++)
            if (Pixel(x, row + i) != color)
                return false;
        return true;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void CheckColumns(string how)
    {
        s_how = how;
        CX16.Bitmap.Clear(0);
        Span<byte> first = stackalloc byte[3];
        Span<byte> second = stackalloc byte[3];
        Span<ushort> across = stackalloc ushort[3];
        Span<ushort> start = stackalloc ushort[3];
        Span<ushort> step = stackalloc ushort[3];
        for (int i = 0; i < 3; i++)
        {
            first[i] = 2;
            second[i] = 22;
            across[i] = (ushort)(3 + i);
        }
        step[0] = 256;                  // a texel a row
        step[1] = 128;                  // each texel twice
        start[2] = 2 * 256 + 128;       // from the third, and every other one
        step[2] = 512;
        CX16.Affine.Columns(10, 4, 30, first, second, across, start, step, 1, 2);
        Check("above and below the texture", Plain(10, 4, 2, 1) && Plain(10, 26, 8, 2));
        Check("the texture, a texel a row", Textured(10, 6, 20, 3, 0, 256));
        Check("twice as large", Textured(11, 6, 20, 4, 0, 128));
        Check("from a place in it, shrunk", Textured(12, 6, 20, 5, 640, 512));
        Check("and no wider or taller", Pixel(9, 10) == 0 && Pixel(13, 10) == 0 && Pixel(10, 3) == 0
            && Pixel(10, 34) == 0);
        CX16.Affine.Columns(-1, 100, 30, first, second, across, start, step, 1, 2);
        Check("cut off at the left", Textured(0, 102, 20, 4, 0, 128) && Textured(1, 102, 20, 5, 640, 512)
            && Pixel(2, 102) == 0);
        CX16.Affine.Columns(319, 100, 30, first, second, across, start, step, 1, 2);
        Check("cut off at the right", Textured(319, 102, 20, 3, 0, 256) && Pixel(0, 130) == 0);
        CX16.VPoke(256 * 320 + 30, 77);         // a mark just past the last row
        CX16.Affine.Columns(30, 250, 30, first, second, across, start, step, 1, 2);
        Check("past the picture, to row 255", Plain(30, 250, 2, 1) && Textured(30, 252, 4, 3, 0, 256)
            && Pixel(30, 256) == 77);
        CX16.Affine.Columns(40, 0, 30, first.Slice(0, 0), second, across, start, step, 1, 2);
        CX16.Affine.Columns(41, 256, 30, first, second, across, start, step, 1, 2);
        CX16.Affine.Columns(42, 0, 0, first, second, across, start, step, 1, 2);
        Check("nothing of no width, height or place", Pixel(40, 0) == 0 && Pixel(42, 0) == 0);
        first[0] = 0;
        second[0] = 0;
        CX16.VPoke(256 * 320 + 50, 77);
        CX16.Affine.Columns(50, 0, 1000, first.Slice(0, 1), second, across, start, step, 1, 2);
        Check("all 256 rows below", Plain(50, 0, 256, 2) && Pixel(50, 256) == 77);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void CheckShow()
    {
        bool shows = CX16.Bitmap.Show(128) && CX16.Peek(0x9F2F) >> 2 == 20 && CX16.Bitmap.Show(0) && CX16.Peek(0x9F2F) >> 2 == 0;
        Check("the picture from another row", shows);
        Check("not from every row", !CX16.Bitmap.Show(100) && !CX16.Bitmap.Show(-32) && !CX16.Bitmap.Show(256));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void CheckView()
    {
        Texture();
        // From the first square east along a corridor, which ends 4.5 squares on.
        Start(17, 1);
        Cast();
        Draw();
        Check("far off: ceiling, wall, floor", Pixel(40, s_page) == Ceiling && Pixel(40, s_page + 119) == Floor
            && s_first[40] >= 47 && s_first[40] <= 49 && Pixel(40, s_page + s_first[40] - 1) == Ceiling
            && Pixel(40, s_page + s_first[40]) > 7);
        // Half a square nearer, where rounded distances would step: level to its ends.
        s_progress = 128;
        Cast();
        bool level = true;
        for (int column = 31; column < 49; column++)
            level &= s_first[column] == s_first[40];
        Check("and so to its ends", level);
        // Turned south, where a wall is half a square away: it fills the view.
        s_angle = 256;
        Cast();
        Draw();
        Check("near: all wall", s_first[40] == 0 && s_second[40] == 120 && Pixel(40, s_page) > 7
            && Pixel(40, s_page + 119) > 7);
    }

    public static int Main()
    {
        Prepare();
        ShowView();
        // Tile 1 everywhere, its pixels all different, for the checks.
        byte[] tile = new byte[64];
        for (int i = 0; i < 64; i++)
            tile[i] = (byte)(64 + i);
        CX16.Affine.SetTile(1, tile);
        CX16.Affine.Source(8);
        for (int i = 0; i < 64; i++)
            CX16.Affine.SetMap(i & 7, i >> 3, 1);
        CheckColumns(" (FX)");
        bool fx = CX16.HasVeraFx;
        CX16.UseVeraFx = false;
        CheckColumns(" (software)");
        CX16.UseVeraFx = fx;
        s_how = "";
        CheckShow();
        CheckView();

        Start(17, CX16.Entropy);
        uint started = CX16.Ticks, last = started;
        int pictures = 0;
        do
        {
            Cast();
            Draw();
            pictures++;
            uint now = CX16.Ticks;
            Advance((int)Math.Min(now - last, 12u) * 4);
            last = now;
        }
        while (CX16.ReadKey() == 0);
        int jiffies = (int)(last - started);

        // Setting the mode puts the zoom back, but neither the picture's first row
        // nor the text's layer, which was switched off.
        CX16.Bitmap.Show(0);
        CX16.SetMode(CX16.Text80x60);
        CX16.Poke(0x9F25, 0);
        CX16.Poke(0x9F29, s_video);
        Check("the screen is as it was", CX16.Peek(0x9F2A) == 128 && CX16.Peek(0x9F2B) == 128
            && (CX16.Peek(0x9F29) & 0x20) != 0);
        // (Not in the headless test, which ends at once.)
        if (pictures >= 10 && jiffies > 0)
        {
            int tenths = pictures * 600 / jiffies;
            Out.Line((tenths / 10).ToString() + "." + (tenths % 10).ToString() + " pictures a second");
        }
        if (s_failures == 0)
            Out.Line("All " + s_checks.ToString() + " checks passed.");
        else
            Out.Line(s_failures.ToString() + " of " + s_checks.ToString() + " checks FAILED, the first: " + s_firstFailure);
        return s_failures;
    }
}
