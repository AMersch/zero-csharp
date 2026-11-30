// Example and test: Maze.cs's walk with walls of brick, drawn in text mode out of
// PETSCII characters, as the C64 and the PET would. Any key ends it.
//
// 80 rays, a column of characters each. The mortar is not a picture scaled to the
// wall but lines where its rows and joints fall, so it stays thin and sharp near
// and far; half blocks give the walls' tops and bottoms 120 steps. Each column is
// a few runs of equal cells, which CX16.TextColumns writes at once; the picture
// is drawn into a hidden page and then shown (CX16.ShowText).
//
// The checks try the text pages, the character set and the view (Maze.cs checks
// the walk). Exit code = number of failed checks.
// Build: ./build.sh --cx16 MazePetscii    Run: ./run.sh --cx16 --window MazePetscii

using System;
using System.Runtime.CompilerServices;

namespace MazePetsciiSample;

public static class Program
{
    const int Rays = 80, TextRows = 60, ViewHeight = 120;
    const int Ceiling = 6, Floor = 11;                  // blue, dark gray
    const int Light = 8, LightMortar = 15, Dark = 9, DarkMortar = 12;      // orange and brown bricks

    // Screen codes of the PETSCII graphics set: blank, half blocks, and lines two
    // pixels thick at the top, the bottom, the left and two of those together.
    const byte Blank = 0x20, LowerHalf = 0x62, UpperHalf = 0xE2;
    const byte Top = 0x77, Bottom = 0x6F, Left = 0x74, TopLeft = 0x4F, BottomLeft = 0x4C;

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

    static int s_cell, s_way, s_progress, s_turn, s_angle;
    static ushort s_random = 1;

    // What the rays found: where along its wall, which side, a corner before it; how tall.
    static readonly byte[] s_u = new byte[Rays];
    static readonly byte[] s_flags = new byte[Rays];
    static readonly ushort[] s_tall = new ushort[Rays];

    static readonly byte[] s_runs = new byte[Rays * 11 * 3];    // 11 runs a column at most
    static int s_length, s_page;

    static int s_checks, s_failures;
    static string s_firstFailure;

    static void Check(string name, bool ok)
    {
        s_checks++;
        if (!ok && s_failures++ == 0)
            s_firstFailure = name;
    }

    // ---- the tables -------------------------------------------------------------------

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
        for (int i = 0; i < 768; i++)
            s_full[i] = (ushort)(6912 / (2 * i + 1));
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
        byte before = 0;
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
            s_u[column] = (byte)hit;
            s_flags[column] = (byte)(side | (column > 0 && side != before ? 2 : 0));
            before = side;
            s_tall[column] = s_full[ahead];
            a = (a + 2) & 1023;
        }
    }

    // The picture as runs for TextColumns. It counts in bytes and 16 bits where it
    // can, and writes through a pointer: C#'s 32-bit numbers and the check of each
    // array index are slow on this processor. So written, this takes a third of the
    // time it took.
    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Compose()
    {
        byte[] runs = s_runs, us = s_u, flags = s_flags;
        ushort[] tall = s_tall;
        byte previous = us[0];
        unsafe
        {
        // SAFETY: s_runs has room for 11 runs a column, more than any column takes.
        fixed (byte* start = runs)
        {
        byte* p = start;        // runs has room for 11 runs a column, more than any takes
        for (byte column = 0; column < Rays; column++)
        {
            byte at = us[column], flag = flags[column];
            // A joint stands left of this column: in the even courses at the ends of
            // a square and its middle, in the odd ones a quarter of a square on.
            byte even = Left, odd = Left;
            if ((flag & 2) == 0)
            {
                if (((at ^ previous) & 0x80) == 0)
                    even = Blank;
                if ((((byte)(at + 64) ^ (byte)(previous + 64)) & 0x80) == 0)
                    odd = Blank;
            }
            previous = at;
            byte wall = Light, color = (byte)(Light * 16 + LightMortar);
            if ((flag & 1) != 0)
            {
                wall = Dark;
                color = (byte)(Dark * 16 + DarkMortar);
            }

            ushort full = tall[column];
            byte height = full > ViewHeight ? (byte)ViewHeight : (byte)full;
            byte top = (byte)((byte)(ViewHeight - height) >> 1);            // in half rows
            byte bottom = (byte)(top + height);
            byte row = (byte)((byte)(top + 1) >> 1), last = (byte)(bottom >> 1);

            *p++ = (byte)(top >> 1);
            *p++ = Blank;
            *p++ = Ceiling * 16;
            if ((top & 1) != 0)
            {
                *p++ = 1;
                *p++ = LowerHalf;
                *p++ = (byte)(Ceiling * 16 + wall);
            }
            byte inCourse = even;
            if (full >= 16)             // farther off there is no mortar
            {
                // Four courses: the lines between them, in half rows of the screen.
                short quarter = (short)(full >> 2);
                short line = (short)(60 - quarter);
                for (byte k = 1; k < 4; k++, line += quarter)
                {
                    short lineRow = (short)(line >> 1);
                    // The courses below and above this line: odd and even by turns.
                    byte below = (k & 1) != 0 ? odd : even, above = (k & 1) != 0 ? even : odd;
                    if (lineRow < row)
                    {
                        inCourse = below;
                        continue;
                    }
                    if (lineRow >= last)
                        break;
                    byte here = (byte)lineRow;
                    *p++ = (byte)(here - row);
                    *p++ = inCourse;
                    *p++ = color;
                    // The line's cell belongs to the course below or above the line.
                    *p++ = 1;
                    if ((line & 1) == 0)
                        *p++ = below == Left ? TopLeft : Top;
                    else
                        *p++ = above == Left ? BottomLeft : Bottom;
                    *p++ = color;
                    row = (byte)(here + 1);
                    inCourse = below;
                }
            }
            else
                inCourse = Blank;
            if (last > row)
            {
                *p++ = (byte)(last - row);
                *p++ = inCourse;
                *p++ = color;
            }
            if ((bottom & 1) != 0)
            {
                *p++ = 1;
                *p++ = UpperHalf;
                *p++ = (byte)(Floor * 16 + wall);
            }
            *p++ = (byte)(TextRows - (byte)((byte)(bottom + 1) >> 1));
            *p++ = Blank;
            *p++ = Floor * 16;
        }
        s_length = (int)(p - start);
        }
        }
    }

    // Into the hidden page, which is then shown.
    static void Draw()
    {
        Compose();
        s_page ^= 1;
        CX16.TextColumns(s_page, 0, TextRows, new ReadOnlySpan<byte>(s_runs, 0, s_length));
        CX16.ShowText(s_page);
    }

    // ---- the checks -------------------------------------------------------------------

    // A cell of a text page: the screen code and, times 256, the color.
    static int Cell(int page, int column, int row)
    {
        int address = (page == 0 ? 0x1B000 : 0) + row * 256 + column * 2;
        return CX16.VPeek(address) + CX16.VPeek(address + 1) * 256;
    }

    static bool Cells(int page, int column, int row, int cell, int times)
    {
        for (int i = 0; i < times; i++)
            if (Cell(page, column, row + i) != cell)
                return false;
        return true;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void CheckColumns()
    {
        Span<byte> runs = stackalloc byte[12];
        // Columns 4 and 5: 2 cells and 3, then 5 in one.
        runs[0] = 2;
        runs[1] = 1;
        runs[2] = 0x12;
        runs[3] = 3;
        runs[4] = 2;
        runs[5] = 0x34;
        runs[6] = 5;
        runs[7] = 3;
        runs[8] = 0x56;
        for (int page = 0; page < 2; page++)
        {
            for (int column = 3; column <= 6; column++)
                CX16.TextColumns(page, column, 6, Blanks(6));
            CX16.TextColumns(page, 4, 5, runs.Slice(0, 9));
            Check("a column's runs", Cells(page, 4, 0, 0x1201, 2) && Cells(page, 4, 2, 0x3402, 3));
            Check("the next column's", Cells(page, 5, 0, 0x5603, 5));
            Check("and nothing else", Cell(page, 3, 0) == 32 && Cell(page, 6, 0) == 32 && Cell(page, 4, 5) == 32);
        }
        CX16.TextColumns(1, 4, 4, runs.Slice(6, 3));
        Check("a run longer than the column is cut", Cells(1, 4, 0, 0x5603, 4) && Cell(1, 4, 4) == 0x3402);
        CX16.TextColumns(1, 3, 6, runs.Slice(0, 2));
        CX16.TextColumns(1, 128, 6, runs);
        CX16.TextColumns(1, -1, 6, runs);
        CX16.TextColumns(2, 3, 6, runs);
        Check("nothing of half a run, or outside", Cell(1, 3, 0) == 32 && Cell(1, 0, 0) != 0x1201);
        Check("two pages and no more", CX16.ShowText(1) && CX16.ShowText(0) && !CX16.ShowText(2));
    }

    static byte[] Blanks(int rows)
    {
        byte[] run = new byte[3];
        run[0] = (byte)rows;
        run[1] = 32;
        return run;
    }

    // The pictures of the character with code 65: 8 bytes, here their sum.
    static int Glyph()
    {
        int sum = 0;
        for (int i = 0; i < 8; i++)
            sum += CX16.VPeek(0x1F000 + 65 * 8 + i);
        return sum;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void CheckCharset()
    {
        int iso = Glyph();
        bool graphics = CX16.SetCharset(CX16.CharsetGraphics) && Glyph() != iso;
        Check("another set, other pictures", graphics);
        Check("and back", CX16.SetCharset(CX16.CharsetIso) && Glyph() == iso);
        Check("no other set", !CX16.SetCharset(0) && !CX16.SetCharset(4) && Glyph() == iso);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void CheckView()
    {
        // From the first square east along a corridor, which ends 4.5 squares on.
        Start(17, 1);
        Cast();
        Draw();
        Check("far off: ceiling, wall, floor", Cell(s_page, 40, 0) == Blank + Ceiling * 16 * 256
            && Cell(s_page, 40, 59) == Blank + Floor * 16 * 256 && (Cell(s_page, 40, 28) >> 12) == Light);
        int top = 0;
        while (top < 30 && (Cell(s_page, 40, top) >> 12) == Ceiling)
            top++;
        Check("as tall as its distance says", top >= 23 && top <= 24);
        Check("a line of mortar across its middle", Cell(s_page, 40, 30) % 256 == Top
            || Cell(s_page, 40, 30) % 256 == TopLeft);
        // Half a square nearer, where rounded distances would step: level to its ends.
        s_progress = 128;
        Cast();
        bool level = true;
        for (int column = 31; column < 49; column++)
            level &= s_tall[column] == s_tall[40];
        Check("and so to its ends", level);
        // Turned south, where a wall is half a square away: it fills the view.
        s_angle = 256;
        Cast();
        Draw();
        Check("near: all wall", (Cell(s_page, 40, 0) >> 12) == Dark && (Cell(s_page, 40, 59) >> 12) == Dark);
    }

    // Blanks with Out's colors over page 0, which still holds the last picture.
    [MethodImpl(MethodImplOptions.NoInlining)]
    static void ClearScreen()
    {
        byte[] run = new byte[3];
        run[0] = TextRows;
        run[1] = 32;
        run[2] = CX16.White + 16 * CX16.Blue;
        for (int column = 0; column < Rays; column++)
            CX16.TextColumns(0, column, TextRows, run);
    }

    public static int Main()
    {
        Prepare();
        CX16.SetMode(CX16.Text80x60);
        CheckColumns();
        CheckCharset();
        CX16.SetCharset(CX16.CharsetGraphics);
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

        // Setting the mode that is on neither shows page 0 nor changes the character set.
        CX16.ShowText(0);
        CX16.SetCharset(CX16.CharsetIso);
        // The pages and the set are as before; what is left is the picture, cleared
        // by BASIC's screen code: CX16.Clear would have the program's end clear again.
        ClearScreen();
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
