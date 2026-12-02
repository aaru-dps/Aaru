// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : CdGraphicsRenderer.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Device structures decoders.
//
// --[ Description ] ----------------------------------------------------------
//
//     Renders the CD+G and CD+EG graphics stored in Compact Disc subchannels.
//
// --[ License ] --------------------------------------------------------------
//
//     This library is free software; you can redistribute it and/or modify
//     it under the terms of the GNU Lesser General Public License as
//     published by the Free Software Foundation; either version 2.1 of the
//     License, or (at your option) any later version.
//
//     This library is distributed in the hope that it will be useful, but
//     WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the GNU
//     Lesser General Public License for more details.
//
//     You should have received a copy of the GNU Lesser General Public
//     License along with this library; if not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System;

namespace Aaru.Decoders.CD;

/// <summary>Renders the CD+G and CD+EG graphics carried in de-interleaved R-W subchannel packs</summary>
/// <remarks>
///     The screen is 300x216 pixels, made of 50x18 tiles of 6x12 pixels, of which the outer tiles are the border. CD+G
///     uses one plane of 4-bit pixels and a 16 colour table. CD+EG adds a second plane, with its own colour table, that
///     is combined with the first one giving 256 colours. CD+EG support is based on public descriptions and has not
///     been verified against real discs.
/// </remarks>
public sealed class CdGraphicsRenderer
{
    /// <summary>Screen width in pixels</summary>
    public const int WIDTH = 300;
    /// <summary>Screen height in pixels</summary>
    public const int HEIGHT = 216;
    /// <summary>Colours in the combined palette</summary>
    public const int PALETTE_COLORS = 256;

    const int TILE_WIDTH  = 6;
    const int TILE_HEIGHT = 12;
    const int COLUMNS     = WIDTH  / TILE_WIDTH;
    const int ROWS        = HEIGHT / TILE_HEIGHT;
    const int DATA_OFFSET = 4;

    const byte MEMORY_PRESET       = 1;
    const byte BORDER_PRESET       = 2;
    const byte MEMORY_CONTROL      = 3;
    const byte TILE_BLOCK_NORMAL   = 6;
    const byte SCROLL_PRESET       = 20;
    const byte SCROLL_COPY         = 24;
    const byte DEFINE_TRANSPARENT  = 28;
    const byte LOAD_CLUT_LOW       = 30;
    const byte LOAD_CLUT_HIGH      = 31;
    const byte TILE_BLOCK_XOR      = 38;
    const int  SCROLL_NONE         = 0;
    const int  SCROLL_RIGHT_DOWN   = 1;
    const int  SCROLL_LEFT_UP      = 2;
    const int  PLANE_MASK_BOTH     = 3;
    const int  PLANE_MASK_FIRST    = 1;
    const int  INSTRUCTION_MASK    = 0x3F;
    const int  COLOR_MASK          = 0x0F;
    const int  SYMBOL_MASK         = 0x3F;
    const int  COMPONENT_MAX_SHIFT = 4;

    readonly ushort[][] _clut   = [new ushort[16], new ushort[16]];
    readonly byte[][]   _planes = [new byte[WIDTH * HEIGHT], new byte[WIDTH * HEIGHT]];
    readonly byte[]     _scratch = new byte[WIDTH * HEIGHT];
    int                 _hOffset;
    int                 _vOffset;
    int                 _writePlanes = PLANE_MASK_FIRST;

    /// <summary>The screen changed since this was last cleared</summary>
    public bool Dirty { get; set; }

    /// <summary>The palette changed since this was last cleared</summary>
    public bool PaletteDirty { get; set; }

    /// <summary>CD+EG packs have been processed, so the second plane is in use</summary>
    public bool Extended { get; private set; }

    /// <summary>Graphics packs with errors, that are only drawn if their mode and instruction are right</summary>
    public int BadPacks { get; private set; }

    /// <summary>Graphics packs that have been processed</summary>
    public int GraphicsPacks { get; private set; }

    /// <summary>Processes a de-interleaved pack</summary>
    /// <param name="pack">24 symbols</param>
    public void ProcessPack(ReadOnlySpan<byte> pack)
    {
        int mode = pack[0] & SYMBOL_MASK;

        if(mode != CdGraphics.MODE_TV_GRAPHICS && mode != CdGraphics.MODE_EXTENDED_GRAPHICS) return;

        // Packs whose errors could not be corrected are still drawn if their mode and instruction are right, as
        // leaving out a XOR tile would leave a mark on screen until it is cleared
        if(!CdGraphics.CheckPParity(pack))
        {
            BadPacks++;

            if(!CdGraphics.CheckQParity(pack)) return;
        }

        GraphicsPacks++;

        bool extended = mode == CdGraphics.MODE_EXTENDED_GRAPHICS;

        if(extended && !Extended)
        {
            Extended     = true;
            PaletteDirty = true;
        }

        // Plain CD+G packs always draw on the first plane, so CD+EG discs still show their CD+G picture
        int                planes = extended ? _writePlanes : PLANE_MASK_FIRST;
        ReadOnlySpan<byte> data   = pack.Slice(DATA_OFFSET, 16);

        switch(pack[1] & INSTRUCTION_MASK)
        {
            case MEMORY_PRESET:
                for(var plane = 0; plane < 2; plane++)
                    if((planes & (1 << plane)) != 0) _planes[plane].AsSpan().Fill((byte)(data[0] & COLOR_MASK));

                Dirty = true;

                break;
            case BORDER_PRESET:
                BorderPreset(planes, (byte)(data[0] & COLOR_MASK));

                break;
            case MEMORY_CONTROL:
                if(extended)
                    _writePlanes = (data[0] & PLANE_MASK_BOTH) == 0 ? PLANE_MASK_FIRST : data[0] & PLANE_MASK_BOTH;

                break;
            case TILE_BLOCK_NORMAL:
                TileBlock(planes, data, false);

                break;
            case TILE_BLOCK_XOR:
                TileBlock(planes, data, true);

                break;
            case SCROLL_PRESET:
                Scroll(planes, data, false);

                break;
            case SCROLL_COPY:
                Scroll(planes, data, true);

                break;
            case LOAD_CLUT_LOW:
                LoadClut(extended ? 1 : 0, 0, data);

                break;
            case LOAD_CLUT_HIGH:
                LoadClut(extended ? 1 : 0, 8, data);

                break;
            case DEFINE_TRANSPARENT:
                // Only meaningful when overlaying video, which does not apply here
                break;
        }
    }

    /// <summary>Gets the screen as one byte per pixel, top to bottom, indexing the palette</summary>
    /// <param name="frame">Receives <see cref="WIDTH" /> x <see cref="HEIGHT" /> bytes</param>
    public void GetFrame(Span<byte> frame)
    {
        byte[] first  = _planes[0];
        byte[] second = _planes[1];

        for(var i = 0; i < WIDTH * HEIGHT; i++) frame[i] = (byte)((second[i] << 4) | first[i]);
    }

    /// <summary>Gets the palette as red, green and blue bytes</summary>
    /// <param name="palette">Receives <see cref="PALETTE_COLORS" /> x 3 bytes</param>
    public void GetPalette(Span<byte> palette)
    {
        for(var index = 0; index < PALETTE_COLORS; index++)
        {
            ushort first  = _clut[0][index & COLOR_MASK];
            ushort second = _clut[1][index >> 4];

            for(var component = 0; component < 3; component++)
            {
                int shift = 8 - component * COMPONENT_MAX_SHIFT;
                int high  = (first  >> shift) & COLOR_MASK;
                int low   = (second >> shift) & COLOR_MASK;

                // CD+G 4-bit components are expanded to the full range, CD+EG uses the second plane as the low bits
                palette[index * 3 + component] = (byte)(Extended ? (high << 4) | low : high * 17);
            }
        }
    }

    void BorderPreset(int planes, byte color)
    {
        for(var plane = 0; plane < 2; plane++)
        {
            if((planes & (1 << plane)) == 0) continue;

            byte[] pixels = _planes[plane];

            for(var y = 0; y < HEIGHT; y++)
            {
                bool borderLine = y is < TILE_HEIGHT or >= HEIGHT - TILE_HEIGHT;

                for(var x = 0; x < WIDTH; x++)
                    if(borderLine || x is < TILE_WIDTH or >= WIDTH - TILE_WIDTH) pixels[y * WIDTH + x] = color;
            }
        }

        Dirty = true;
    }

    void TileBlock(int planes, ReadOnlySpan<byte> data, bool xor)
    {
        var color0 = (byte)(data[0] & COLOR_MASK);
        var color1 = (byte)(data[1] & COLOR_MASK);
        int row    = data[2] & 0x1F;
        int column = data[3] & 0x3F;

        if(row >= ROWS || column >= COLUMNS) return;

        for(var plane = 0; plane < 2; plane++)
        {
            if((planes & (1 << plane)) == 0) continue;

            byte[] pixels = _planes[plane];

            for(var line = 0; line < TILE_HEIGHT; line++)
            {
                int bits = data[4 + line] & SYMBOL_MASK;

                // The tile is placed relative to the current scroll offsets
                int y = (row * TILE_HEIGHT + line + _vOffset) % HEIGHT;

                for(var pixel = 0; pixel < TILE_WIDTH; pixel++)
                {
                    int  x     = (column * TILE_WIDTH + pixel + _hOffset) % WIDTH;
                    byte color = (bits & (0x20 >> pixel)) != 0 ? color1 : color0;

                    if(xor)
                        pixels[y * WIDTH + x] ^= color;
                    else
                        pixels[y * WIDTH + x] = color;
                }
            }
        }

        Dirty = true;
    }

    void Scroll(int planes, ReadOnlySpan<byte> data, bool copy)
    {
        var color      = (byte)(data[0] & COLOR_MASK);
        int hCommand   = (data[1] & 0x30) >> 4;
        int vCommand   = (data[2] & 0x30) >> 4;
        int hOffset    = Math.Min(data[1] & 0x07, TILE_WIDTH  - 1);
        int vOffset    = Math.Min(data[2] & 0x0F, TILE_HEIGHT - 1);
        int horizontal = hOffset - _hOffset;
        int vertical   = vOffset - _vOffset;

        _hOffset = hOffset;
        _vOffset = vOffset;

        horizontal += hCommand switch
                      {
                          SCROLL_RIGHT_DOWN => TILE_WIDTH,
                          SCROLL_LEFT_UP    => -TILE_WIDTH,
                          _                 => SCROLL_NONE
                      };

        vertical += vCommand switch
                    {
                        SCROLL_RIGHT_DOWN => TILE_HEIGHT,
                        SCROLL_LEFT_UP    => -TILE_HEIGHT,
                        _                 => SCROLL_NONE
                    };

        if(horizontal == 0 && vertical == 0) return;

        for(var plane = 0; plane < 2; plane++)
        {
            if((planes & (1 << plane)) == 0) continue;

            byte[] pixels = _planes[plane];

            for(var y = 0; y < HEIGHT; y++)
            {
                int sourceY = y - vertical;

                for(var x = 0; x < WIDTH; x++)
                {
                    int sourceX = x - horizontal;

                    if(sourceX is >= 0 and < WIDTH && sourceY is >= 0 and < HEIGHT)
                    {
                        _scratch[y * WIDTH + x] = pixels[sourceY * WIDTH + sourceX];
                    }
                    else if(copy)
                    {
                        _scratch[y * WIDTH + x] =
                            pixels[(sourceY + HEIGHT) % HEIGHT * WIDTH + (sourceX + WIDTH) % WIDTH];
                    }
                    else
                    {
                        _scratch[y * WIDTH + x] = color;
                    }
                }
            }

            Array.Copy(_scratch, pixels, pixels.Length);
        }

        Dirty = true;
    }

    void LoadClut(int table, int first, ReadOnlySpan<byte> data)
    {
        for(var i = 0; i < 8; i++)
        {
            int high = data[i * 2]     & SYMBOL_MASK;
            int low  = data[i * 2 + 1] & SYMBOL_MASK;

            int red   = (high >> 2) & COLOR_MASK;
            int green = ((high & 0x03) << 2) | ((low >> 4) & 0x03);
            int blue  = low & COLOR_MASK;

            _clut[table][first + i] = (ushort)((red << 8) | (green << 4) | blue);
        }

        PaletteDirty = true;
    }
}