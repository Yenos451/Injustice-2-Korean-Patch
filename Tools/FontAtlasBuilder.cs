// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Injustice2KorTools
{
    public class FontAtlasResult
    {
        public byte[] GfxBlob;
        public byte[] Bc4Pixels;
        public int TexWidth;
        public int TexHeight;
        public int GlyphCount;
        public int UsedHeight;
    }

    public static class FontAtlasBuilder
    {
        public static char[] BuildStandardKoreanCharset(HashSet<char> extraChars)
        {
            var set = new HashSet<char>();

            // 1. Printable ASCII (0x0020..0x007E)
            for (int c = 0x0020; c <= 0x007E; c++) set.Add((char)c);

            // 2. All 2,350 KS X 1001 Hangul syllables (EUC-KR 0xB0A1..0xC8FE)
            Encoding cp949 = Encoding.GetEncoding(949);
            byte[] pair = new byte[2];
            for (int hi = 0xB0; hi <= 0xC8; hi++)
            {
                for (int lo = 0xA1; lo <= 0xFE; lo++)
                {
                    pair[0] = (byte)hi;
                    pair[1] = (byte)lo;
                    string s = cp949.GetString(pair);
                    if (s.Length == 1 && s[0] >= 0xAC00 && s[0] <= 0xD7A3)
                        set.Add(s[0]);
                }
            }

            // 3. Korean Compatibility Jamo
            for (int c = 0x3131; c <= 0x3163; c++) set.Add((char)c);

            // 4. Modern punctuation & UI symbols
            char[] extras = new char[] {
                '\u00A0', '\u00A9', '\u00AE', '\u00B0', '\u00B1', '\u00B7',
                '\u00C0', '\u00C7', '\u00CA', '\u00D7', '\u00E9', '\u00F1', '\u00F7', '\u00FC',
                '\u2013', '\u2014', '\u2018', '\u2019', '\u201C', '\u201D', '\u2022', '\u2026', '\u203B', '\u2122', '\u221E',
                '\u25A0', '\u25A1', '\u25B2', '\u25BC', '\u25C6', '\u25CB', '\u25CF', '\u2605', '\u2606',
                '\u3000', '\u3001', '\u3002', '\u300C', '\u300D', '\u300E', '\u300F',
                '\uFF01', '\uFF1A', '\uFF1F'
            };
            foreach (char c in extras) set.Add(c);

            if (extraChars != null)
            {
                foreach (char c in extraChars)
                    if (c >= 0x0020 && c != 0xFFFD) set.Add(c);
            }

            var list = new List<char>(set);
            list.Sort();
            return list.ToArray();
        }

        private class PackedGlyph
        {
            public char Char;
            public short AdvanceTwips;
            public bool HasInk;
            public int DstX, DstY, CellW, CellH;
            public float OrigPxX, OrigPxY;
            public float U1, V1, U2, V2, Ox, Oy;
            public byte[] Pixels;
        }

        public static FontAtlasResult Build(
            string fontFamilyName,
            string fontWeightName,
            string swfFontName,
            string swfExportName,
            string texFileName,
            int texWidth,
            int texHeight,
            int nominalSize,
            int padPixels,
            char[] charset)
        {
            FontWeight weight = FontWeights.SemiBold;
            if (string.Equals(fontWeightName, "Normal", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(fontWeightName, "Regular", StringComparison.OrdinalIgnoreCase)) weight = FontWeights.Normal;
            else if (string.Equals(fontWeightName, "Medium", StringComparison.OrdinalIgnoreCase)) weight = FontWeights.Medium;
            else if (string.Equals(fontWeightName, "SemiBold", StringComparison.OrdinalIgnoreCase)) weight = FontWeights.SemiBold;
            else if (string.Equals(fontWeightName, "Bold", StringComparison.OrdinalIgnoreCase)) weight = FontWeights.Bold;

            var family = new FontFamily(fontFamilyName);
            var typeface = new Typeface(family, FontStyles.Normal, weight, FontStretches.Normal);

            // Calibrated to Scaleform GFx 4.x Injustice 2 official fonts
            double emPx = nominalSize * (1024.0 / 1440.0);

            int scratchSize = Math.Max(96, (int)Math.Ceiling(emPx * 2.2));
            int drawX = scratchSize / 4;
            int drawY = scratchSize / 5;
            var rtb = new RenderTargetBitmap(scratchSize, scratchSize, 96, 96, PixelFormats.Pbgra32);
            byte[] bgra = new byte[scratchSize * scratchSize * 4];
            var dv = new DrawingVisual();
            var white = Brushes.White;

            var glyphs = new List<PackedGlyph>(charset.Length);

            foreach (char ch in charset)
            {
                var ft = new FormattedText(
                    ch.ToString(),
                    CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,
                    typeface,
                    emPx,
                    white,
                    1.0);

                double advPx = ft.WidthIncludingTrailingWhitespace;
                double baselinePx = ft.Baseline;
                int advTwipsInt = (int)Math.Round((advPx / emPx) * 20480.0);
                if (advTwipsInt > 32767) advTwipsInt = 32767;
                if (advTwipsInt < 0) advTwipsInt = 0;

                var pg = new PackedGlyph { Char = ch, AdvanceTwips = (short)advTwipsInt, HasInk = false };

                if (!char.IsWhiteSpace(ch))
                {
                    using (DrawingContext dc = dv.RenderOpen())
                        dc.DrawText(ft, new Point(drawX, drawY));
                    rtb.Clear();
                    rtb.Render(dv);
                    rtb.CopyPixels(bgra, scratchSize * 4, 0);

                    int minX = scratchSize, minY = scratchSize, maxX = -1, maxY = -1;
                    for (int y = 0; y < scratchSize; y++)
                    {
                        int row = y * scratchSize * 4;
                        for (int x = 0; x < scratchSize; x++)
                        {
                            if (bgra[row + x * 4 + 3] > 0)
                            {
                                if (x < minX) minX = x;
                                if (x > maxX) maxX = x;
                                if (y < minY) minY = y;
                                if (y > maxY) maxY = y;
                            }
                        }
                    }

                    if (maxX >= minX && maxY >= minY)
                    {
                        int inkW = maxX - minX + 1;
                        int inkH = maxY - minY + 1;
                        int cw = inkW + padPixels * 2;
                        int chH = inkH + padPixels * 2;
                        byte[] pix = new byte[cw * chH];
                        for (int y = 0; y < inkH; y++)
                        {
                            int srcRow = (minY + y) * scratchSize * 4;
                            int dstRow = (y + padPixels) * cw + padPixels;
                            for (int x = 0; x < inkW; x++)
                                pix[dstRow + x] = bgra[srcRow + (minX + x) * 4 + 3];
                        }
                        pg.HasInk = true;
                        pg.CellW = cw;
                        pg.CellH = chH;
                        pg.Pixels = pix;
                        pg.OrigPxX = (float)(drawX - (minX - padPixels));
                        pg.OrigPxY = (float)((drawY + baselinePx) - (minY - padPixels));
                    }
                }
                glyphs.Add(pg);
            }

            // Pack glyphs in shelves into texWidth x texHeight alpha canvas (4px aligned for zero BC4 block bleed)
            var order = new List<int>(glyphs.Count);
            for (int i = 0; i < glyphs.Count; i++)
                if (glyphs[i].HasInk) order.Add(i);
            order.Sort((a, b) =>
            {
                int cmp = glyphs[b].CellH.CompareTo(glyphs[a].CellH);
                return cmp != 0 ? cmp : glyphs[b].CellW.CompareTo(glyphs[a].CellW);
            });

            byte[] atlas = new byte[texWidth * texHeight];
            int curX = 0, curY = 0, rowH = 0;
            foreach (int idx in order)
            {
                var g = glyphs[idx];
                int alignedW = (g.CellW + 3) & ~3;
                int alignedH = (g.CellH + 3) & ~3;
                if (curX + alignedW > texWidth)
                {
                    curX = 0;
                    curY += rowH;
                    rowH = 0;
                }
                if (curY + alignedH > texHeight)
                    throw new InvalidOperationException(string.Format("Font atlas overflow at {0}x{1}! Reduce NominalSize or increase TexHeight.", texWidth, texHeight));

                g.DstX = curX;
                g.DstY = curY;
                for (int y = 0; y < g.CellH; y++)
                    Buffer.BlockCopy(g.Pixels, y * g.CellW, atlas, (curY + y) * texWidth + curX, g.CellW);

                g.U1 = (float)g.DstX / texWidth;
                g.V1 = (float)g.DstY / texHeight;
                g.U2 = (float)(g.DstX + g.CellW) / texWidth;
                g.V2 = (float)(g.DstY + g.CellH) / texHeight;
                g.Ox = (g.DstX + g.OrigPxX) / (float)texWidth;
                g.Oy = (g.DstY + g.OrigPxY) / (float)texHeight;

                curX += alignedW;
                if (alignedH > rowH) rowH = alignedH;
            }
            int usedHeight = curY + rowH;

            // Encode single-channel alpha atlas to 4bpp PF_BC4 (ATI1, 8 bytes per 4x4 block)
            byte[] bc4 = EncodeBc4(atlas, texWidth, texHeight);

            // Build Scaleform GFx v15 stripped GFX blob (without AS3 tags; injected dynamically from vanilla at install)
            byte[] gfx = BuildStrippedGfxV15(swfFontName, swfExportName, texFileName, texWidth, texHeight, (byte)padPixels, (ushort)nominalSize, glyphs);

            return new FontAtlasResult
            {
                GfxBlob = gfx,
                Bc4Pixels = bc4,
                TexWidth = texWidth,
                TexHeight = texHeight,
                GlyphCount = glyphs.Count,
                UsedHeight = usedHeight
            };
        }

        private static byte[] EncodeBc4(byte[] alpha, int w, int h)
        {
            int bxCount = w / 4, byCount = h / 4;
            byte[] outBuf = new byte[bxCount * byCount * 8];
            int outPos = 0;
            byte[] blk = new byte[16];
            int[] pal = new int[8];

            for (int by = 0; by < byCount; by++)
            {
                for (int bx = 0; bx < bxCount; bx++)
                {
                    byte minA = 255, maxA = 0;
                    for (int py = 0; py < 4; py++)
                    {
                        int row = (by * 4 + py) * w + bx * 4;
                        for (int px = 0; px < 4; px++)
                        {
                            byte a = alpha[row + px];
                            blk[py * 4 + px] = a;
                            if (a < minA) minA = a;
                            if (a > maxA) maxA = a;
                        }
                    }

                    outBuf[outPos] = maxA;
                    outBuf[outPos + 1] = minA;

                    ulong bits = 0;
                    if (maxA != minA)
                    {
                        pal[0] = maxA;
                        pal[1] = minA;
                        pal[2] = (6 * maxA + 1 * minA) / 7;
                        pal[3] = (5 * maxA + 2 * minA) / 7;
                        pal[4] = (4 * maxA + 3 * minA) / 7;
                        pal[5] = (3 * maxA + 4 * minA) / 7;
                        pal[6] = (2 * maxA + 5 * minA) / 7;
                        pal[7] = (1 * maxA + 6 * minA) / 7;

                        for (int i = 0; i < 16; i++)
                        {
                            int av = blk[i];
                            int bestIdx = 0, bestErr = Math.Abs(av - pal[0]);
                            for (int p = 1; p < 8; p++)
                            {
                                int err = Math.Abs(av - pal[p]);
                                if (err < bestErr) { bestErr = err; bestIdx = p; }
                            }
                            bits |= ((ulong)bestIdx) << (i * 3);
                        }
                    }
                    for (int k = 0; k < 6; k++)
                        outBuf[outPos + 2 + k] = (byte)((bits >> (k * 8)) & 0xFF);

                    outPos += 8;
                }
            }
            return outBuf;
        }

        private static void WriteTag(BinaryWriter bw, int tagCode, byte[] payload)
        {
            int len = payload.Length;
            if (len < 63)
            {
                bw.Write((ushort)((tagCode << 6) | len));
            }
            else
            {
                bw.Write((ushort)((tagCode << 6) | 0x3F));
                bw.Write(len);
            }
            if (len > 0) bw.Write(payload);
        }

        private static byte[] BuildStrippedGfxV15(
            string swfFontName,
            string swfExportName,
            string texFileName,
            int texWidth,
            int texHeight,
            byte padPixels,
            ushort nominalSize,
            List<PackedGlyph> glyphs)
        {
            using (var ms = new MemoryStream())
            using (var bw = new BinaryWriter(ms))
            {
                // GFX v15 header (matches official Injustice 2 ui_c_inGameFonts.xxx & _chi.xxx)
                bw.Write((byte)'G');
                bw.Write((byte)'F');
                bw.Write((byte)'X');
                bw.Write((byte)15);
                bw.Write((uint)0); // FileLength placeholder

                // Exact Injustice 2 SWF Stage RECT (10 bytes: 1920x1080) + FPS 60.0 + FrameCount 1
                bw.Write(new byte[] { 0x88, 0x00, 0x01, 0x2C, 0x00, 0x00, 0x00, 0x2A, 0x30, 0x00 });
                bw.Write((ushort)0x3C00);
                bw.Write((ushort)1);

                // Tag 1000: ExporterInfo (exact match to Injustice 2)
                using (var tms = new MemoryStream())
                using (var tbw = new BinaryWriter(tms))
                {
                    tbw.Write((ushort)0x0401);
                    tbw.Write((uint)0x00000011);
                    tbw.Write((ushort)13);
                    tbw.Write((byte)0);
                    byte[] swfNameBytes = Encoding.ASCII.GetBytes(swfExportName);
                    tbw.Write((byte)swfNameBytes.Length);
                    tbw.Write(swfNameBytes);
                    tbw.Write((ushort)0);
                    WriteTag(bw, 1000, tms.ToArray());
                }

                // Tag 69: FileAttributes (ActionScript3 = 0x08, exact match to Injustice 2!)
                WriteTag(bw, 69, new byte[] { 0x08, 0x00, 0x00, 0x00 });

                // Tag 9: SetBackgroundColor
                WriteTag(bw, 9, new byte[] { 0xFF, 0x00, 0xFF });

                // Tag 86: DefineSceneAndFrameLabelData ("Scene 1")
                WriteTag(bw, 86, new byte[] { 0x01, 0x00, 0x53, 0x63, 0x65, 0x6E, 0x65, 0x20, 0x31, 0x00, 0x00 });

                // Tag 75: DefineFont3 (stripped layout, calibrated to official ui_c_inGameFonts_chi.xxx)
                using (var tms = new MemoryStream())
                using (var tbw = new BinaryWriter(tms))
                {
                    tbw.Write((ushort)1);
                    tbw.Write((byte)0x84);
                    tbw.Write((byte)2);
                    byte[] nameBytes = Encoding.UTF8.GetBytes(swfFontName + "\0");
                    tbw.Write((byte)nameBytes.Length);
                    tbw.Write(nameBytes);
                    tbw.Write((ushort)glyphs.Count);

                    tbw.Write((ushort)0);
                    tbw.Write((ushort)4);

                    foreach (var g in glyphs) tbw.Write((ushort)g.Char);

                    // Ascent=18080, Descent=5180, Leading=2780 (exact match to official M Ying Hei PRC W4 Main)
                    tbw.Write((short)18080);
                    tbw.Write((short)5180);
                    tbw.Write((short)2780);

                    foreach (var g in glyphs) tbw.Write(g.AdvanceTwips);
                    for (int i = 0; i < glyphs.Count; i++) tbw.Write((ushort)0x0008);
                    tbw.Write((ushort)0); // KerningCount = 0

                    WriteTag(bw, 75, tms.ToArray());
                }

                // Tag 1002: FontTextureInfo
                using (var tms = new MemoryStream())
                using (var tbw = new BinaryWriter(tms))
                {
                    tbw.Write((uint)0x00060000);
                    tbw.Write((ushort)13);
                    byte[] fnBytes = Encoding.ASCII.GetBytes(texFileName);
                    tbw.Write((byte)fnBytes.Length);
                    tbw.Write(fnBytes);
                    tbw.Write((ushort)texWidth);
                    tbw.Write((ushort)texHeight);
                    tbw.Write(padPixels);
                    tbw.Write(nominalSize);
                    tbw.Write((ushort)glyphs.Count);

                    foreach (var g in glyphs)
                    {
                        tbw.Write(g.U1); tbw.Write(g.V1);
                        tbw.Write(g.U2); tbw.Write(g.V2);
                        tbw.Write(g.Ox); tbw.Write(g.Oy);
                    }

                    tbw.Write((ushort)1);
                    tbw.Write((ushort)1);
                    tbw.Write((ushort)glyphs.Count);
                    for (int i = 0; i < glyphs.Count; i++)
                    {
                        tbw.Write((ushort)i);
                        tbw.Write((ushort)i);
                    }
                    WriteTag(bw, 1002, tms.ToArray());
                }

                // Tag 1: ShowFrame & Tag 0: End (AS3 Tag 82 & 76 are injected dynamically before Tag 1)
                WriteTag(bw, 1, new byte[0]);
                WriteTag(bw, 0, new byte[0]);

                byte[] result = ms.ToArray();
                Array.Copy(BitConverter.GetBytes((uint)result.Length), 0, result, 4, 4);
                return result;
            }
        }
    }
}
