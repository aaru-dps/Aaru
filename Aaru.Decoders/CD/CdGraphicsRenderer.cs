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
///     Follows the TV graphics and extended TV graphics modes of IEC 60908. The graphics memory holds 50x18 fonts of
///     6x12 pixels. The outer fonts are hidden and only used for scrolling, the visible screen being 288x192 pixels,
///     shifted by the scroll pointers, surrounded by a border of its own colour. Extended TV graphics adds a
///     secondary memory, used either as a second independent 16 colour picture, displayed alone or mixed with the
///     primary one, or as the upper 4 bits of a 256 colour picture with a colour table of 18-bit colours. A decoder
///     without a channel selector only draws channels 0 and 1, and so does this one.
/// </remarks>
public sealed class CdGraphicsRenderer
{
    /// <summary>Frame width in pixels, including the border</summary>
    public const int WIDTH          = 300;
    /// <summary>Frame height in pixels, including the border</summary>
    public const int HEIGHT         = 216;
    /// <summary>Colours in the palette</summary>
    public const int PALETTE_COLORS = 256;

    const int FONT_WIDTH   = 6;
    const int FONT_HEIGHT  = 12;
    const int COLUMNS      = WIDTH  / FONT_WIDTH;
    const int ROWS         = HEIGHT / FONT_HEIGHT;
    const int DATA_OFFSET  = 4;
    const int MAX_CHANNEL  = 1;
    const int COLOR_MASK   = 0x0F;
    const int SYMBOL_MASK  = 0x3F;
    const int MEMORIES     = 2;
    const int PRIMARY      = 1;
    const int SECONDARY    = 2;
    const int BOTH         = PRIMARY | SECONDARY;
    const int DISPLAY_ONE  = 0;
    const int DISPLAY_MIX  = 3;
    const int COPY_FORWARD = 1;
    const int COPY_BACK    = 2;

    // TV graphics instructions
    const byte PRESET_MEMORY      = 1;
    const byte PRESET_BORDER      = 2;
    const byte WRITE_FONT         = 6;
    const byte SCROLL_PRESET      = 20;
    const byte SCROLL_COPY        = 24;
    const byte DEFINE_TRANSPARENT = 28;
    const byte LOAD_CLUT_LOW      = 30;
    const byte LOAD_CLUT_HIGH     = 31;
    const byte XOR_FONT           = 38;

    // Extended TV graphics instructions
    const byte MEMORY_CONTROL       = 3;
    const byte WRITE_ADDITIONAL     = 6;
    const byte XOR_ADDITIONAL       = 14;
    const byte LOAD_COLOR_FIRST     = 16;
    const byte LOAD_COLOR_LAST      = 47;
    const byte LOAD_ADDITIONAL_LAST = 63;

    // 18-bit colours, 6 bits per component: masks keeping the lower 2 and the upper 4 bits of each
    const uint LOWER_BITS_MASK = 0x030C3;
    const uint UPPER_BITS_MASK = 0x3CF3C;

    readonly byte[] _border = new byte[MEMORIES];

    // Colour tables of 18-bit colours for the 256 colour state, the pending one is activated by memory control
    readonly uint[]   _clut256         = new uint[PALETTE_COLORS];
    readonly uint[]   _clut256Pending  = new uint[PALETTE_COLORS];
    readonly ushort[] _clut16Primary   = new ushort[16];
    readonly ushort[] _clut16Secondary = new ushort[16];
    readonly byte[][] _memory          = [new byte[WIDTH * HEIGHT], new byte[WIDTH * HEIGHT]];
    readonly byte[]   _scratch         = new byte[WIDTH * HEIGHT];

    // Display mode: 0 for the 256 colour state, 1 primary, 2 secondary, 3 both mixed
    int _display = PRIMARY;
    int _ph;
    int _pv;

    // Memories the TV graphics instructions work on
    int _working = PRIMARY;

    /// <summary>The screen changed since this was last cleared</summary>
    public bool Dirty { get; set; }

    /// <summary>The palette changed since this was last cleared</summary>
    public bool PaletteDirty { get; set; }

    /// <summary>Extended TV graphics (CD+EG) packs have been processed</summary>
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
        // leaving out a XOR font would leave a mark on screen until it is cleared
        if(!CdGraphics.CheckParity(pack))
        {
            BadPacks++;

            if(CdGraphics.CheckPParity(pack) || !CdGraphics.CheckQParity(pack)) return;
        }

        GraphicsPacks++;

        ReadOnlySpan<byte> data        = pack.Slice(DATA_OFFSET, 16);
        int                instruction = pack[1] & SYMBOL_MASK;

        if(mode == CdGraphics.MODE_EXTENDED_GRAPHICS)
            ProcessExtended(instruction, data);
        else
            ProcessTvGraphics(instruction, data);
    }

    void ProcessTvGraphics(int instruction, ReadOnlySpan<byte> data)
    {
        bool onePlane = _display == DISPLAY_ONE;

        // In the 256 colour state they only work when both memories are selected
        if(onePlane && _working != BOTH) return;

        // In the 256 colour state fonts go to the primary memory, presets clear the secondary one
        int fontTargets = onePlane ? PRIMARY : _working;

        switch(instruction)
        {
            case PRESET_MEMORY:
                Preset(_working, data[0] & COLOR_MASK, onePlane);
                _ph   = 0;
                _pv   = 0;
                Dirty = true;

                break;
            case PRESET_BORDER:
                for(var memory = 0; memory < MEMORIES; memory++)
                {
                    if((_working & (1 << memory)) != 0)
                        _border[memory] = (byte)(onePlane && memory == 1 ? 0 : data[0] & COLOR_MASK);
                }

                Dirty = true;

                break;
            case WRITE_FONT:
                WriteFont(fontTargets, data, false);

                break;
            case XOR_FONT:
                WriteFont(fontTargets, data, true);

                break;
            case SCROLL_PRESET:
                Scroll(data, false, onePlane);

                break;
            case SCROLL_COPY:
                Scroll(data, true, onePlane);

                break;
            case LOAD_CLUT_LOW:
                LoadClut16(0, data);

                break;
            case LOAD_CLUT_HIGH:
                LoadClut16(8, data);

                break;
            case DEFINE_TRANSPARENT:
                // Only meaningful when overlaying video, which does not apply here
                break;
        }
    }

    void ProcessExtended(int instruction, ReadOnlySpan<byte> data)
    {
        if(!Extended)
        {
            Extended     = true;
            PaletteDirty = true;
        }

        bool onePlane = _display == DISPLAY_ONE;

        switch(instruction)
        {
            case MEMORY_CONTROL:
                MemoryControl(data[0]);

                return;
            case LOAD_COLOR_FIRST or LOAD_COLOR_FIRST + 1 when !onePlane:
                // In the two memories state these load the 16 colour tables, as the TV graphics ones
                LoadClut16((instruction - LOAD_COLOR_FIRST) * 8, data);

                return;
        }

        // The rest only apply to the 256 colour state
        if(!onePlane) return;

        switch(instruction)
        {
            case WRITE_ADDITIONAL:
                WriteFont(SECONDARY, data, false);

                break;
            case XOR_ADDITIONAL:
                WriteFont(SECONDARY, data, true);

                break;
            case >= LOAD_COLOR_FIRST and <= LOAD_COLOR_LAST:
            {
                int first = (instruction - LOAD_COLOR_FIRST) * 8;

                // Upper 4 bits of each 6-bit component, the lower 2 are kept
                for(var i = 0; i < 8; i++)
                {
                    DecodeColor(data[i * 2], data[i * 2 + 1], out int red, out int green, out int blue);
                    uint kept = _clut256Pending[first + i] & LOWER_BITS_MASK;

                    _clut256Pending[first + i] = (uint)((red << 14) | (green << 8) | (blue << 2)) | kept;
                }

                break;
            }
            case > LOAD_COLOR_LAST and <= LOAD_ADDITIONAL_LAST:
            {
                int first = (instruction - LOAD_COLOR_LAST - 1) * 16;

                // Lower 2 bits of each 6-bit component, the upper 4 are kept
                for(var i = 0; i < 16; i++)
                {
                    int  symbol = data[i];
                    uint kept   = _clut256Pending[first + i] & UPPER_BITS_MASK;
                    var  lower  = (uint)(((symbol >> 4) & 3) << 12 | ((symbol >> 2) & 3) << 6 | (symbol & 3));

                    _clut256Pending[first + i] = kept | lower;
                }

                break;
            }
        }
    }

    void MemoryControl(byte value)
    {
        int display = (value >> 2) & 3;
        int working = value        & 3;

        if(display == DISPLAY_ONE)
        {
            // Selecting a single memory in the 256 colour state does nothing
            if(working is PRIMARY or SECONDARY) return;

            // Entering the state, or ending a chain of colour table loads, activates the new colour table
            Array.Copy(_clut256Pending, _clut256, PALETTE_COLORS);
            PaletteDirty = true;
        }

        if(display != _display) PaletteDirty = true;

        _display = display;
        _working = working;
        Dirty    = true;
    }

    void Preset(int targets, int color, bool onePlane)
    {
        for(var memory = 0; memory < MEMORIES; memory++)
        {
            if(onePlane)
                _memory[memory].AsSpan().Fill((byte)(memory == 0 ? color : 0));
            else if((targets & (1 << memory)) != 0) _memory[memory].AsSpan().Fill((byte)color);
        }
    }

    void WriteFont(int targets, ReadOnlySpan<byte> data, bool xor)
    {
        int channel = (((data[0] >> 4) & 3) << 2) | ((data[1] >> 4) & 3);

        if(channel > MAX_CHANNEL) return;

        int color0 = data[0] & COLOR_MASK;
        int color1 = data[1] & COLOR_MASK;
        int row    = data[2] & 0x1F;
        int column = data[3] & 0x3F;

        if(row >= ROWS || column >= COLUMNS) return;

        for(var memory = 0; memory < MEMORIES; memory++)
        {
            if((targets & (1 << memory)) == 0) continue;

            byte[] pixels = _memory[memory];

            for(var line = 0; line < FONT_HEIGHT; line++)
            {
                int bits   = data[4 + line] & SYMBOL_MASK;
                int offset = (row * FONT_HEIGHT + line) * WIDTH + column * FONT_WIDTH;

                for(var pixel = 0; pixel < FONT_WIDTH; pixel++)
                {
                    var color = (byte)((bits & (0x20 >> pixel)) != 0 ? color1 : color0);

                    if(xor)
                        pixels[offset + pixel] ^= color;
                    else
                        pixels[offset + pixel] = color;
                }
            }
        }

        Dirty = true;
    }

    void Scroll(ReadOnlySpan<byte> data, bool copy, bool onePlane)
    {
        int color      = data[0]        & COLOR_MASK;
        int horizontal = (data[1] >> 4) & 3;
        int vertical   = (data[2] >> 4) & 3;

        _ph   = Math.Min(data[1] & 0x07, FONT_WIDTH  - 1);
        _pv   = Math.Min(data[2] & 0x0F, FONT_HEIGHT - 1);
        Dirty = true;

        int dx = horizontal switch
                 {
                     COPY_FORWARD => FONT_WIDTH,
                     COPY_BACK    => -FONT_WIDTH,
                     _            => 0
                 };

        int dy = vertical switch
                 {
                     COPY_FORWARD => FONT_HEIGHT,
                     COPY_BACK    => -FONT_HEIGHT,
                     _            => 0
                 };

        if(dx == 0 && dy == 0) return;

        // In the 256 colour state both memories move together
        int targets = onePlane ? BOTH : _working;

        for(var memory = 0; memory < MEMORIES; memory++)
        {
            if((targets & (1 << memory)) == 0) continue;

            byte[] pixels = _memory[memory];
            var    fill   = (byte)(onePlane && memory == 1 ? 0 : color);

            for(var y = 0; y < HEIGHT; y++)
            {
                int sourceY = y - dy;

                for(var x = 0; x < WIDTH; x++)
                {
                    int sourceX = x - dx;

                    if(sourceX is >= 0 and < WIDTH && sourceY is >= 0 and < HEIGHT)
                    {
                        _scratch[y * WIDTH + x] = pixels[sourceY * WIDTH + sourceX];

                        continue;
                    }

                    _scratch[y * WIDTH + x] = copy
                                                  ? pixels[(sourceY + HEIGHT) % HEIGHT * WIDTH +
                                                           (sourceX + WIDTH)           % WIDTH]
                                                  : fill;
                }
            }

            Array.Copy(_scratch, pixels, pixels.Length);
        }
    }

    void LoadClut16(int first, ReadOnlySpan<byte> data)
    {
        // The 16 colour tables loaded are the ones of the memories being worked on
        int targets = _display == DISPLAY_ONE ? PRIMARY : _working;

        for(var i = 0; i < 8; i++)
        {
            DecodeColor(data[i * 2], data[i * 2 + 1], out int red, out int green, out int blue);
            var color = (ushort)((red << 8) | (green << 4) | blue);

            if((targets & PRIMARY)   != 0) _clut16Primary[first   + i] = color;
            if((targets & SECONDARY) != 0) _clut16Secondary[first + i] = color;
        }

        PaletteDirty = true;
    }

    /// <summary>Decodes a 12-bit colour stored in two symbols: red, green split in two, and blue</summary>
    static void DecodeColor(byte high, byte low, out int red, out int green, out int blue)
    {
        red   = (high & SYMBOL_MASK) >> 2;
        green = ((high & 0x03) << 2) | ((low & SYMBOL_MASK) >> 4);
        blue  = low & COLOR_MASK;
    }

    /// <summary>Gets the frame as one byte per pixel, top to bottom, indexing the palette</summary>
    /// <param name="frame">Receives <see cref="WIDTH" /> x <see cref="HEIGHT" /> bytes</param>
    public void GetFrame(Span<byte> frame)
    {
        byte[] primary   = _memory[0];
        byte[] secondary = _memory[1];

        byte border = _display switch
                      {
                          PRIMARY   => _border[0],
                          SECONDARY => _border[1],
                          _         => (byte)((_border[1] << 4) | _border[0])
                      };

        for(var y = 0; y < HEIGHT; y++)
        {
            for(var x = 0; x < WIDTH; x++)
            {
                if(x is < FONT_WIDTH or >= WIDTH - FONT_WIDTH || y is < FONT_HEIGHT or >= HEIGHT - FONT_HEIGHT)
                {
                    frame[y * WIDTH + x] = border;

                    continue;
                }

                // The visible screen starts at the scroll pointers inside the font at row 1, column 1
                int offset = (y + _pv) * WIDTH + x + _ph;

                frame[y * WIDTH + x] = _display switch
                                       {
                                           PRIMARY   => primary[offset],
                                           SECONDARY => secondary[offset],

                                           // The secondary memory is the upper half of the index
                                           _ => (byte)((secondary[offset] << 4) | primary[offset])
                                       };
            }
        }
    }

    /// <summary>Gets the palette as red, green and blue bytes</summary>
    /// <param name="palette">Receives <see cref="PALETTE_COLORS" /> x 3 bytes</param>
    public void GetPalette(Span<byte> palette)
    {
        palette[..(PALETTE_COLORS * 3)].Clear();

        switch(_display)
        {
            case DISPLAY_ONE:
                for(var i = 0; i < PALETTE_COLORS; i++)
                {
                    uint color = _clut256[i];

                    palette[i * 3]     = Expand6((color >> 12) & SYMBOL_MASK);
                    palette[i * 3 + 1] = Expand6((color >> 6)  & SYMBOL_MASK);
                    palette[i * 3 + 2] = Expand6(color         & SYMBOL_MASK);
                }

                break;
            case DISPLAY_MIX:
                // Components of both memories are added, saturating
                for(var i = 0; i < PALETTE_COLORS; i++)
                {
                    ushort first  = _clut16Primary[i & COLOR_MASK];
                    ushort second = _clut16Secondary[i >> 4];

                    for(var component = 0; component < 3; component++)
                    {
                        int shift = 8                               - component * 4;
                        int sum   = ((first >> shift) & COLOR_MASK) + ((second >> shift) & COLOR_MASK);

                        palette[i * 3 + component] = (byte)(Math.Min(sum, COLOR_MASK) * 17);
                    }
                }

                break;
            default:
                ushort[] clut = _display == SECONDARY ? _clut16Secondary : _clut16Primary;

                for(var i = 0; i < 16; i++)
                {
                    palette[i * 3]     = (byte)(((clut[i] >> 8) & COLOR_MASK) * 17);
                    palette[i * 3 + 1] = (byte)(((clut[i] >> 4) & COLOR_MASK) * 17);
                    palette[i * 3 + 2] = (byte)((clut[i]        & COLOR_MASK) * 17);
                }

                break;
        }
    }

    static byte Expand6(uint value) => (byte)((value << 2) | (value >> 4));
}