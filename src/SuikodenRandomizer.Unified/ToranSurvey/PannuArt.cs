using System;
using StarsOfDestiny.Liberation;

namespace SuikodenRandomizer.AvatarPlugin;

// Original low-resolution art. An immutable image is uploaded once per battle.
// Bottom-up RGBA is shared between the Unity and Windows renderers.
internal sealed class PannuArt
{
    internal int Width { get; }
    internal int Height { get; }
    internal byte[] Pixels { get; }
    private PannuArt(int width, int height)
    {
        Width = width;
        Height = height;
        Pixels = new byte[width * height * 4];
    }
    private void Fill(int x, int y, int w, int h, int color)
    {
        for (int j = Math.Max(0, y); j < Math.Min(Height, y + h); j++)
            for (int i = Math.Max(0, x); i < Math.Min(Width, x + w); i++)
            {
                int offset = ((Height - 1 - j) * Width + i) * 4;
                Pixels[offset] = (byte)(color >> 16);
                Pixels[offset + 1] = (byte)(color >> 8);
                Pixels[offset + 2] = (byte)color;
                Pixels[offset + 3] = 255;
            }
    }

    private void Tree(int x, int y)
    {
        Fill(x - 5, y + 6, 12, 3, 0x526238);
        Fill(x - 1, y + 2, 3, 6, 0x483427);
        for (int row = 0; row < 14; row++)
        {
            int r = 1 + row / 2 - (row == 8 ? 2 : 0);
            Fill(x - r, y - 9 + row, 2 * r, 2, 0x213e38);
            Fill(x - r + 1, y - 9 + row, r, 1, row % 5 < 3 ? 0x58813e : 0x3c693c);
            Fill(x, y - 9 + row, r - 1, 1, 0x2d553c);
        }
        Fill(x - 2, y - 7, 2, 3, 0xa0b65e);
    }

    private void Ground()
    {
        var random = new Random(413);
        for (int p = 0; p < PannuBattle.Size; p++)
        {
            int x = p % 13 * 32, y = p / 13 * 32;
            char type = PannuBattle.Tile(p);
            int color = type switch
            {
                '#' or 'G' => 0x736355,
                '=' => 0xc9af76,
                'B' or '~' => 0x337688,
                'T' => 0x798c46,
                _ => random.Next(2) == 0 ? 0x9aa652 : 0x98a252
            };
            Fill(x, y, 32, 32, color);
            for (int i = 0; i < 44; i++)
            {
                int u = x + random.Next(30), v = y + random.Next(31);
                Fill(u, v, random.Next(1, 4), random.Next(1, 3), color + (i % 2 == 0 ? 0x0c0c08 : -0x0a0807));
            }
            if (type == 'T')
            {
                Tree(x + 9, y + 10); Tree(x + 23, y + 11); Tree(x + 15, y + 23);
            }
            if (type == '~')
            {
                Fill(x, y, 32, 4, 0x375f57);
                Fill(x, y + 29, 32, 3, 0x62967c);
                for (int j = 0; j < 10; j++)
                {
                    int a = x + random.Next(23), b = y + random.Next(5, 28);
                    Fill(a, b, 5, 1, 0x6ab1b1);
                    Fill(a + 5, b - 1, 4, 1, 0x89c9b5);
                }
            }
            if (type == 'B')
            {
                Fill(x + 1, y, 30, 32, 0x583721);
                for (int j = 0; j < 32; j += 4)
                {
                    Fill(x + 2, y + j, 28, 3, 0xb07743);
                    Fill(x + 4, y + j, 23, 1, 0xd6a464);
                }
                foreach (int k in new[] { 2, 27 })
                {
                    Fill(x + k, y, 3, 32, 0x754126);
                    Fill(x + k, y, 1, 32, 0xf3c87c);
                }
            }
            if (type == '#')
            {
                for (int row = 0; row < 4; row++)
                    for (int j = -1; j < 3; j++)
                    {
                        int left = j * 16 + row % 2 * 8;
                        int start = Math.Max(0, left), w = Math.Min(32, left + 15) - start;
                        Fill(x + start, y + row * 8, w, 7, random.Next(2) == 0 ? 0x948878 : 0xada18a);
                        Fill(x + start, y + row * 8, w, 1, 0xdbc99f);
                    }
                if (y == 0)
                {
                    Fill(x, y + 8, 32, 3, 0x645744);
                    for (int j = 0; j < 32; j += 16) Fill(x + j + 4, y, 8, 8, 0x474f4e);
                }
                else
                {
                    Fill(x, y + 28, 32, 4, 0x564c3d);
                    Fill(x + 14, y + 10, 4, 10, 0x473b34);
                }
            }
            if (type == 'G')
            {
                Fill(x, y, 32, 32, 0x513326);
                for (int i = 0; i < 6; i++) Fill(x + i * 5 + 1, y + 2, 4, 29, 0x85512e);
                Fill(x, y + 5, 32, 3, 0xd7aa54);
                Fill(x, y + 25, 32, 3, 0xd7aa54);
                for (int i = -9; i <= 9; i++)
                {
                    int w = Math.Max(0, 8 - Math.Abs(i) * 2);
                    Fill(x + 15 - w, y + 16 + i, 2 * w + 2, 1, 0xffe192);
                }
            }
            Fill(x, y, 32, 1, 0x586044);
            Fill(x, y, 1, 32, 0x586044);
        }
    }

    private void Soldier(int x, int y, int team, CompanyClass job, bool captain)
    {
        const int outline = 0x142238, gold = 0xffd27b, gleam = 0xfff2be;
        int coat = team == 1 ? 0xac3c34 : 0x235ba3, trim = team == 1 ? 0xff9270 : 0x71c9ef;
        Fill(x + 1, y + 21, 23, 3, outline);
        Fill(x + 4, y + 24, 17, 1, outline);
        Fill(x + 2, y + 21, 21, 2, trim);
        Fill(x + 5, y + 23, 15, 1, coat);
        for (int i = 0; i < 2; i++)
        {
            int leg = x + 6 + i * 8;
            Fill(leg, y + 18, 5, 4, outline);
            Fill(leg + 1, y + 19, 3, 1, 0xb38250);
        }
        Fill(x + 4, y + 11, 17, 8, outline);
        Fill(x + 5, y + 12, 15, 6, coat);
        Fill(x + 9, y + 12, 6, 6, trim);
        Fill(x + 6, y + 16, 13, 1, gold);
        Fill(x + 6, y + 5, 13, 8, outline);
        Fill(x + 8, y + 7, 9, 5, 0xf3ae75);
        Fill(x + 9, y + 8, 7, 3, 0xffd198);
        Fill(x + 9, y + 8, 2, 2, outline);
        Fill(x + 14, y + 8, 2, 2, outline);
        Fill(x + 6, y + 3, 13, 5, outline);
        Fill(x + 8, y + 2, 9, 1, outline);
        int hat = job switch { CompanyClass.Archer => 0x629442, CompanyClass.Rune => 0xa078de, CompanyClass.Scout => 0x31765d, _ => 0xaac5d8 };
        Fill(x + 7, y + 4, 11, 3, hat);
        Fill(x + 9, y + 3, 7, 2, hat);
        Fill(x + 9, y + 4, 4, 1, gleam);
        if (job == CompanyClass.Rune)
        {
            for (int i = 0; i < 6; i++) Fill(x + 12 - i, y + i, i * 2 + 1, 1, hat);
            Fill(x + 3, y + 6, 19, 2, 0x704b9e);
            Fill(x + 20, y + 8, 2, 12, gold);
            Fill(x + 19, y + 6, 4, 4, gleam);
        }
        if (job == CompanyClass.Guard)
        {
            Fill(x + 14, y + 12, 9, 8, outline);
            Fill(x + 15, y + 13, 7, 6, gold);
            Fill(x + 16, y + 14, 5, 4, coat);
            Fill(x + 18, y + 13, 1, 6, gleam);
        }
        if (job == CompanyClass.Rider)
        {
            Fill(x + 10, y, 5, 5, coat);
            Fill(x + 8, y, 4, 2, trim);
            Fill(x + 17, y + 11, 6, 9, 0x754327);
            Fill(x + 18, y + 10, 6, 5, 0xc3894a);
            Fill(x + 19, y + 11, 2, 1, outline);
        }
        if (job is CompanyClass.Archer or CompanyClass.Scout)
        {
            Fill(x + 6, y + 6, 13, 2, trim);
            Fill(x + 4, y + 5, 3, 4, coat);
            if (job == CompanyClass.Archer)
                for (int i = -5; i <= 5; i++) Fill(x + 21 - Math.Abs(i) / 2, y + 14 + i, 2, 1, gold);
        }
        if (captain)
        {
            Fill(x + 6, y + 4, 13, 3, gold);
            for (int i = 6; i <= 16; i += 5) Fill(x + i, y + 1, 3, 4, gleam);
            Fill(x + 11, y + 4, 3, 2, coat);
        }
    }

    internal static PannuArt Create(int key)
    {
        if (key == 0)
        {
            var ground = new PannuArt(416, 288);
            ground.Ground();
            return ground;
        }
        var sprite = new PannuArt(26, 26);
        sprite.Soldier(0, 0, key >= 6 ? 1 : 0, (CompanyClass)((key - 1) % 5), key == 11);
        return sprite;
    }
}
