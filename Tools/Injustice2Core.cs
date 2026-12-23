// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Runtime.InteropServices;

namespace Injustice2KorTools
{
    public class CoalescedEntry
    {
        public string Path;
        public string Content;
        public bool IsUnicode;
    }

    public class ValidationIssue
    {
        public string Severity; // ERROR, WARN
        public string File;
        public string Section;
        public string Key;
        public string Message;
    }

    public static class Injustice2Core
    {
        // AES-256-ECB key is loaded dynamically at runtime from the user's own Injustice2.exe
        // (located 72 bytes before the standard FIPS-197 AES Te0 lookup table).
        // Zero proprietary game keys or binaries are hardcoded in this source file.
        private static byte[] _aesKey = null;

        private static readonly byte[] AesTe0Sig = new byte[] {
            0xA5, 0x63, 0x63, 0xC6, 0x84, 0x7C, 0x7C, 0xF8,
            0x99, 0x77, 0x77, 0xEE, 0x8D, 0x7B, 0x7B, 0xF6
        };

        public static void SetAesKey(byte[] key)
        {
            if (key == null || key.Length != 32)
                throw new ArgumentException("AES-256 key must be exactly 32 bytes.");
            _aesKey = (byte[])key.Clone();
        }

        public static bool IsAesKeyLoaded { get { return _aesKey != null && _aesKey.Length == 32; } }

        private static bool VerifyCandidateKey(byte[] candidateKey, byte[] coalescedSample16)
        {
            if (coalescedSample16 == null || coalescedSample16.Length < 16) return true;
            using (var aes = Aes.Create())
            {
                aes.KeySize = 256;
                aes.Mode = CipherMode.ECB;
                aes.Padding = PaddingMode.None;
                aes.Key = candidateKey;
                byte[] dec = new byte[16];
                using (var d = aes.CreateDecryptor())
                    d.TransformBlock(coalescedSample16, 0, 16, dec, 0);
                int numStrings = BitConverter.ToInt32(dec, 0);
                int firstLen = BitConverter.ToInt32(dec, 4);
                return (numStrings >= 2 && numStrings <= 500 && (numStrings % 2) == 0 &&
                        Math.Abs(firstLen) >= 4 && Math.Abs(firstLen) <= 512);
            }
        }

        /// <summary>
        /// Dynamically locates the 32-byte AES-256 key from the user's legally owned Injustice2.exe.
        /// Verifies candidate keys against a 16-byte sample from Config\Coalesced.ini.
        /// </summary>
        public static void InitAesKeyFromExe(string exePath, string coalescedSamplePath = null)
        {
            if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath))
                throw new FileNotFoundException("Injustice2.exe not found for dynamic key initialization.", exePath);

            byte[] sample16 = null;
            if (!string.IsNullOrEmpty(coalescedSamplePath) && File.Exists(coalescedSamplePath))
            {
                using (var fs = File.OpenRead(coalescedSamplePath))
                {
                    if (fs.Length >= 16)
                    {
                        sample16 = new byte[16];
                        fs.Read(sample16, 0, 16);
                    }
                }
            }

            byte[] exeBytes = File.ReadAllBytes(exePath);
            int limit = exeBytes.Length - AesTe0Sig.Length;
            int[] offsets = new[] { 72, 32, 64, 40, 48 };

            for (int i = 128; i <= limit; i++)
            {
                if (exeBytes[i] != 0xA5 || exeBytes[i + 1] != 0x63 || exeBytes[i + 2] != 0x63 || exeBytes[i + 3] != 0xC6)
                    continue;

                bool sigMatch = true;
                for (int j = 4; j < AesTe0Sig.Length; j++)
                {
                    if (exeBytes[i + j] != AesTe0Sig[j]) { sigMatch = false; break; }
                }
                if (!sigMatch) continue;

                foreach (int backOff in offsets)
                {
                    if (i < backOff) continue;
                    byte[] cand = new byte[32];
                    Array.Copy(exeBytes, i - backOff, cand, 0, 32);
                    if (sample16 != null)
                    {
                        if (VerifyCandidateKey(cand, sample16))
                        {
                            _aesKey = cand;
                            return;
                        }
                    }
                    else if (backOff == 72)
                    {
                        // Verify Rcon prefix right after the 32-byte key: 00 00 00 01 00 00 00 02
                        if (exeBytes[i - 40] == 0x00 && exeBytes[i - 39] == 0x00 && exeBytes[i - 38] == 0x00 && exeBytes[i - 37] == 0x01 &&
                            exeBytes[i - 36] == 0x00 && exeBytes[i - 35] == 0x00 && exeBytes[i - 34] == 0x00 && exeBytes[i - 33] == 0x02)
                        {
                            _aesKey = cand;
                            return;
                        }
                    }
                }
            }

            throw new InvalidOperationException("Injustice2.exe에서 AES-256 테이블을 찾지 못했습니다. 최신 Steam 정품 버전인지 확인하세요.");
        }

        private static byte[] RequireAesKey()
        {
            if (_aesKey == null || _aesKey.Length != 32)
                throw new InvalidOperationException("AES-256 key is not initialized. Call InitAesKeyFromExe first.");
            return _aesKey;
        }

        // =========================================================================
        // 1. AES-256-ECB Coalesced Container (.ini / .ENG / .CHI / .kor)
        // =========================================================================

        public static byte[] DecryptAes256Ecb(byte[] data)
        {
            byte[] key = RequireAesKey();
            using (var aes = Aes.Create())
            {
                aes.KeySize = 256;
                aes.Mode = CipherMode.ECB;
                aes.Padding = PaddingMode.None;
                aes.Key = key;
                int n = (data.Length / 16) * 16;
                byte[] outBuf = new byte[n];
                using (var dec = aes.CreateDecryptor())
                    dec.TransformBlock(data, 0, n, outBuf, 0);
                return outBuf;
            }
        }

        public static byte[] EncryptAes256Ecb(byte[] plain)
        {
            byte[] key = RequireAesKey();
            int paddedLen = ((plain.Length + 15) / 16) * 16;
            byte[] padded = new byte[paddedLen];
            Array.Copy(plain, 0, padded, 0, plain.Length);
            using (var aes = Aes.Create())
            {
                aes.KeySize = 256;
                aes.Mode = CipherMode.ECB;
                aes.Padding = PaddingMode.None;
                aes.Key = key;
                byte[] outBuf = new byte[paddedLen];
                using (var enc = aes.CreateEncryptor())
                    enc.TransformBlock(padded, 0, paddedLen, outBuf, 0);
                return outBuf;
            }
        }

        private static string ReadFString(byte[] buf, ref int pos, out bool isUnicode)
        {
            int len = BitConverter.ToInt32(buf, pos);
            pos += 4;
            if (len == 0) { isUnicode = false; return ""; }
            if (len > 0)
            {
                isUnicode = false;
                string s = Encoding.ASCII.GetString(buf, pos, len - 1);
                pos += len;
                return s;
            }
            else
            {
                isUnicode = true;
                int chars = -len;
                string s = Encoding.Unicode.GetString(buf, pos, (chars - 1) * 2);
                pos += chars * 2;
                return s;
            }
        }

        private static void WriteFString(BinaryWriter bw, string s, bool unicode)
        {
            if (s == null) s = "";
            if (unicode)
            {
                bw.Write(-(s.Length + 1));
                byte[] b = Encoding.Unicode.GetBytes(s);
                bw.Write(b);
                bw.Write((ushort)0);
            }
            else
            {
                byte[] b = Encoding.ASCII.GetBytes(s);
                bw.Write(b.Length + 1);
                bw.Write(b);
                bw.Write((byte)0);
            }
        }

        public static List<CoalescedEntry> UnpackCoalesced(string path)
        {
            byte[] dec = DecryptAes256Ecb(File.ReadAllBytes(path));
            int pos = 0;
            int numStrings = BitConverter.ToInt32(dec, pos);
            pos += 4;
            int numFiles = numStrings / 2;
            var list = new List<CoalescedEntry>(numFiles);
            for (int i = 0; i < numFiles; i++)
            {
                bool u1, u2;
                string p = ReadFString(dec, ref pos, out u1);
                string c = ReadFString(dec, ref pos, out u2);
                list.Add(new CoalescedEntry { Path = p, Content = c, IsUnicode = u1 || u2 });
            }
            return list;
        }

        public static void PackCoalesced(string outPath, List<CoalescedEntry> entries)
        {
            using (var ms = new MemoryStream())
            using (var bw = new BinaryWriter(ms))
            {
                bw.Write(entries.Count * 2);
                foreach (var e in entries)
                {
                    WriteFString(bw, e.Path, e.IsUnicode);
                    WriteFString(bw, e.Content, e.IsUnicode);
                }
                byte[] enc = EncryptAes256Ecb(ms.ToArray());
                string dir = Path.GetDirectoryName(Path.GetFullPath(outPath));
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllBytes(outPath, enc);
            }
        }

        // =========================================================================
        // 2. Dynamic Engine INI Patcher ([KnownLanguages.*], [GFxFonts.kor], [GFxFontLib.kor])
        // =========================================================================

        public static string PatchEngineIniForKor(string engIni, string swfFontName = "Injustice2Kor", string fontLibGfx = "ui_c_inGameFonts_kor.gfx")
        {
            string eol = engIni.Contains("\r\n") ? "\r\n" : "\n";
            var lines = new List<string>(engIni.Replace("\r\n", "\n").Split('\n'));
            var outLines = new List<string>(lines.Count + 32);

            string curSec = "";
            bool hasKorWorld = false, hasKorAll = false;
            bool skipExistingKorFontSec = false;

            for (int i = 0; i < lines.Count; i++)
            {
                string line = lines[i];
                string t = line.Trim();

                if (t.StartsWith("[") && t.EndsWith("]"))
                {
                    // Before leaving [KnownLanguages.World] or [KnownLanguages.All], inject KOR=ENG if absent
                    if (curSec.Equals("KnownLanguages.World", StringComparison.OrdinalIgnoreCase) && !hasKorWorld)
                    {
                        outLines.Add("KOR=ENG");
                        hasKorWorld = true;
                    }
                    if (curSec.Equals("KnownLanguages.All", StringComparison.OrdinalIgnoreCase) && !hasKorAll)
                    {
                        outLines.Add("KOR=ENG");
                        hasKorAll = true;
                    }

                    curSec = t.Substring(1, t.Length - 2);
                    skipExistingKorFontSec = curSec.Equals("GFxFonts.kor", StringComparison.OrdinalIgnoreCase) ||
                                             curSec.Equals("GFxFontLib.kor", StringComparison.OrdinalIgnoreCase);
                    if (skipExistingKorFontSec) continue;
                    outLines.Add(line);
                    continue;
                }

                if (skipExistingKorFontSec) continue;

                if (curSec.Equals("KnownLanguages.World", StringComparison.OrdinalIgnoreCase) && t.StartsWith("KOR=", StringComparison.OrdinalIgnoreCase))
                    hasKorWorld = true;
                if (curSec.Equals("KnownLanguages.All", StringComparison.OrdinalIgnoreCase) && t.StartsWith("KOR=", StringComparison.OrdinalIgnoreCase))
                    hasKorAll = true;

                outLines.Add(line);
            }

            // Append [GFxFonts.kor] and [GFxFontLib.kor] cleanly
            outLines.Add("");
            outLines.Add("[GFxFonts.kor]");
            outLines.Add("HUDText=" + swfFontName);
            outLines.Add("SmallText=" + swfFontName);
            outLines.Add("ShadowText=" + swfFontName);
            outLines.Add("MainText=" + swfFontName);
            outLines.Add("TimerText=" + swfFontName);
            outLines.Add("TitleText=" + swfFontName);
            outLines.Add("");
            outLines.Add("[GFxFontLib.kor]");
            outLines.Add("FontLib=" + fontLibGfx);
            outLines.Add("");

            return string.Join(eol, outLines.ToArray());
        }

        // =========================================================================
        // 3. Oodle Dynamic Loader & 64-bit UE3 Font v2 (.xxx) Dynamic Assembler
        // =========================================================================

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibraryW(string lpFileName);

        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)]
        private static extern IntPtr GetProcAddress(IntPtr hModule, string procName);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate long FnOodleLZDecompress(
            byte[] compBuf, long compBufSize,
            byte[] rawBuf, long rawLen,
            int fuzzSafe, int checkCRC, int verbosity,
            IntPtr decBufBase, long decBufSize,
            IntPtr fpCallback, IntPtr callbackUserData,
            IntPtr decoderMemory, long decoderMemorySize,
            int threadPhase);

        private static FnOodleLZDecompress _oodleDecompress = null;

        private static FnOodleLZDecompress LoadOodle(string oodleDllPath)
        {
            if (_oodleDecompress != null) return _oodleDecompress;
            if (!File.Exists(oodleDllPath))
                throw new FileNotFoundException("oo2core_4_win64.dll을 찾을 수 없습니다.", oodleDllPath);
            IntPtr hMod = LoadLibraryW(oodleDllPath);
            if (hMod == IntPtr.Zero)
                throw new InvalidOperationException("oo2core_4_win64.dll 로드 실패 (Win32 Error " + Marshal.GetLastWin32Error() + ")");
            IntPtr proc = GetProcAddress(hMod, "OodleLZ_Decompress");
            if (proc == IntPtr.Zero)
                throw new InvalidOperationException("OodleLZ_Decompress 함수를 찾을 수 없습니다.");
            _oodleDecompress = (FnOodleLZDecompress)Marshal.GetDelegateForFunctionPointer(proc, typeof(FnOodleLZDecompress));
            return _oodleDecompress;
        }

        public static byte[] UnpackOodleXxx(string xxxPath, string oodleDllPath)
        {
            byte[] data = File.ReadAllBytes(xxxPath);
            uint compFlags = BitConverter.ToUInt32(data, 0x60);
            int chunkCount = BitConverter.ToInt32(data, 0x64);
            if (compFlags == 0 || chunkCount == 0) return data;

            var decomp = LoadOodle(oodleDllPath);
            long totalEnd = 0;
            for (int i = 0; i < chunkCount; i++)
            {
                int o = 0x68 + i * 24;
                long uo = BitConverter.ToInt64(data, o);
                int us = BitConverter.ToInt32(data, o + 8);
                if (uo + us > totalEnd) totalEnd = uo + us;
            }
            byte[] unpacked = new byte[totalEnd];
            // Copy uncompressed summary header: 0x00..0x5F (96B) + CompFlags=0(4B) + ChunkCount=0(4B) + tail summary(64B from 0x68 + chunkCount*24)
            Array.Copy(data, 0, unpacked, 0, 0x60);
            // Clear PKG_StoreCompressed (0x02000000) in PackageFlags @ 0x1C
            uint pkgFlags = BitConverter.ToUInt32(unpacked, 0x1C) & ~0x02000000U;
            Array.Copy(BitConverter.GetBytes(pkgFlags), 0, unpacked, 0x1C, 4);
            // CompressionFlags=0, ChunkCount=0 at 0x60..0x67 (already zero)
            int tailSrc = 0x68 + chunkCount * 24;
            int nameOff = BitConverter.ToInt32(data, 0x24);
            int tailLen = nameOff - 0x68;
            if (tailLen > 0 && tailSrc + tailLen <= data.Length)
                Array.Copy(data, tailSrc, unpacked, 0x68, tailLen);

            for (int i = 0; i < chunkCount; i++)
            {
                int o = 0x68 + i * 24;
                long uo = BitConverter.ToInt64(data, o);
                long co = BitConverter.ToInt64(data, o + 12);
                int p = (int)co + 8;
                long blockSize = BitConverter.ToInt64(data, p); p += 8;
                p += 8;
                long totUncomp = BitConverter.ToInt64(data, p); p += 8;
                int numBlocks = (int)((totUncomp + blockSize - 1) / blockSize);
                long[] bComp = new long[numBlocks];
                long[] bUncomp = new long[numBlocks];
                for (int b = 0; b < numBlocks; b++)
                {
                    bComp[b] = BitConverter.ToInt64(data, p); p += 8;
                    bUncomp[b] = BitConverter.ToInt64(data, p); p += 8;
                }
                long outPos = uo;
                for (int b = 0; b < numBlocks; b++)
                {
                    byte[] compSlice = new byte[bComp[b]];
                    Array.Copy(data, p, compSlice, 0, (int)bComp[b]);
                    byte[] rawSlice = new byte[bUncomp[b]];
                    long ret = decomp(compSlice, compSlice.Length, rawSlice, rawSlice.Length,
                        1, 0, 0, IntPtr.Zero, 0, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, 3);
                    if (ret != bUncomp[b])
                        throw new InvalidDataException("OodleLZ_Decompress 실패 (chunk " + i + ", block " + b + ")");
                    Array.Copy(rawSlice, 0, unpacked, outPos, rawSlice.Length);
                    p += (int)bComp[b];
                    outPos += rawSlice.Length;
                }
            }
            return unpacked;
        }

        private static byte[] ExtractAs3TagsFromVanillaGfx(byte[] vanGfx, int start, int len)
        {
            using (var ms = new MemoryStream())
            {
                int p = start + 8;
                int nbits = (vanGfx[p] >> 3) & 0x1F;
                p += (5 + 4 * nbits + 7) / 8 + 4;
                int end = start + len;
                while (p + 2 <= end)
                {
                    int tagStart = p;
                    ushort tc = BitConverter.ToUInt16(vanGfx, p); p += 2;
                    int tagType = tc >> 6;
                    int tagLen = tc & 0x3F;
                    if (tagLen == 0x3F) { tagLen = BitConverter.ToInt32(vanGfx, p); p += 4; }
                    int next = p + tagLen;
                    if (tagType == 82 || tagType == 76) // DoABC & SymbolClass
                        ms.Write(vanGfx, tagStart, next - tagStart);
                    p = next;
                    if (tagType == 0) break;
                }
                return ms.ToArray();
            }
        }

        private static byte[] InjectAs3TagsBeforeShowFrame(byte[] baseGfx, byte[] as3Tags)
        {
            if (as3Tags == null || as3Tags.Length == 0) return baseGfx;
            // Base GFX ends with Tag 1 (ShowFrame: 40 00) + Tag 0 (End: 00 00) = last 4 bytes
            int insertPos = baseGfx.Length - 4;
            byte[] merged = new byte[baseGfx.Length + as3Tags.Length];
            Array.Copy(baseGfx, 0, merged, 0, insertPos);
            Array.Copy(as3Tags, 0, merged, insertPos, as3Tags.Length);
            Array.Copy(baseGfx, insertPos, merged, insertPos + as3Tags.Length, 4);
            // Update GFX FileLength @ offset 4
            Array.Copy(BitConverter.GetBytes((uint)merged.Length), 0, merged, 4, 4);
            return merged;
        }

        /// <summary>
        /// Zero-Original-Bytes 64-bit UE3 Font v2 Builder:
        /// Uses the user's legally installed vanilla Asset\ui_c_inGameFonts.xxx (3 exports: SwfMovie, Texture2D, CombinedReferencer)
        /// as a clean container template, renames it to ui_c_inGameFonts_kor, preserves vanilla AS3 DoABC/SymbolClass tags,
        /// and injects our original Noto Sans KR GFX + 4bpp PF_BC4 GPU texture atlas.
        /// </summary>
        public static void BuildKorFontPackageV2(
            string vanEngFontXxxPath,
            string oodleDllPath,
            byte[] baseGfxBlob,
            byte[] bc4Pixels,
            int texW,
            int texH,
            string outKorXxxPath)
        {
            byte[] van = UnpackOodleXxx(vanEngFontXxxPath, oodleDllPath);

            int nameCount = BitConverter.ToInt32(van, 0x20);
            int nameOff   = BitConverter.ToInt32(van, 0x24);
            int expCount  = BitConverter.ToInt32(van, 0x2C);
            int expOff    = BitConverter.ToInt32(van, 0x30);
            int impCount  = BitConverter.ToInt32(van, 0x38);
            int impOff    = BitConverter.ToInt32(van, 0x3C);

            if (expCount != 3)
                throw new InvalidDataException("예상치 못한 순정 ui_c_inGameFonts.xxx 구조입니다 (Exports=" + expCount + ").");

            // 1. Extract vanilla AS3 tags (Tag 82 DoABC + Tag 76 SymbolClass) and inject into our GFX
            int vanSwfOff = (int)BitConverter.ToInt64(van, expOff + 56);
            int vanSwfSz  = BitConverter.ToInt32(van, expOff + 52);
            int vanGfxSz  = BitConverter.ToInt32(van, vanSwfOff + 28 + 4);
            byte[] as3Tags = ExtractAs3TagsFromVanillaGfx(van, vanSwfOff + 28, vanGfxSz);
            byte[] finalGfx = InjectAs3TagsBeforeShowFrame(baseGfxBlob, as3Tags);

            // 2. Rebuild Package Summary Header (rename "MainlineManaged.UI.ui_c_inGameFonts" -> "_kor")
            byte[] newSummary;
            using (var ms = new MemoryStream())
            using (var bw = new BinaryWriter(ms))
            {
                bw.Write(van, 0, 0x80); // 0x00..0x7F (includes 24 zero bytes at 0x68..0x7F)
                string newPkgPath = "MainlineManaged.UI.ui_c_inGameFonts_kor";
                byte[] pkgBytes = Encoding.ASCII.GetBytes(newPkgPath);
                bw.Write(pkgBytes.Length + 1);
                bw.Write(pkgBytes);
                bw.Write((byte)0);
                newSummary = ms.ToArray(); // 0xAC bytes!
            }

            // 3. Rebuild NameTable (rename ui_c_inGameFonts -> _kor, ui_c_inGameFonts_F0 -> _kor_F0)
            byte[] newNameTable;
            using (var ms = new MemoryStream())
            using (var bw = new BinaryWriter(ms))
            {
                int np = nameOff;
                for (int i = 0; i < nameCount; i++)
                {
                    int sl = BitConverter.ToInt32(van, np); np += 4;
                    string s = Encoding.ASCII.GetString(van, np, sl - 1);
                    np += sl;
                    if (s.Equals("ui_c_inGameFonts", StringComparison.OrdinalIgnoreCase))
                        s = "ui_c_inGameFonts_kor";
                    else if (s.Equals("ui_c_inGameFonts_F0", StringComparison.OrdinalIgnoreCase))
                        s = "ui_c_inGameFonts_kor_F0";
                    byte[] sb = Encoding.ASCII.GetBytes(s);
                    bw.Write(sb.Length + 1);
                    bw.Write(sb);
                    bw.Write((byte)0);
                }
                newNameTable = ms.ToArray();
            }

            int newNameOff = newSummary.Length;
            int newImpOff  = newNameOff + newNameTable.Length;
            int impBytesLen = impCount * 28;
            int newExpOff  = newImpOff + impBytesLen;
            int expBytesLen = expCount * 72;
            int newSwfOff  = newExpOff + expBytesLen;

            // 4. Build Export[0] SwfMovie (28B prefix + finalGfx + 8B tail)
            byte[] swfPrefix = new byte[28];
            Array.Copy(van, vanSwfOff, swfPrefix, 0, 28);
            Array.Copy(BitConverter.GetBytes(finalGfx.Length + 4), 0, swfPrefix, 16, 4);
            Array.Copy(BitConverter.GetBytes(finalGfx.Length),     0, swfPrefix, 24, 4);
            byte[] swfTail = new byte[8];
            Array.Copy(van, vanSwfOff + vanSwfSz - 8, swfTail, 0, 8);
            int newSwfSz = 28 + finalGfx.Length + 8;

            // 5. Build Export[1] Texture2D (0x14A header + bc4Pixels + 8B tail)
            int vanTexOff = (int)BitConverter.ToInt64(van, expOff + 72 + 56);
            int newTexOff = newSwfOff + newSwfSz;
            byte[] texHeader = new byte[0x14A];
            Array.Copy(van, vanTexOff, texHeader, 0, 0x14A);
            // Patch SizeX (+0x18) & SizeY (+0x34)
            Array.Copy(BitConverter.GetBytes(texW), 0, texHeader, 0x18, 4);
            Array.Copy(BitConverter.GetBytes(texH), 0, texHeader, 0x34, 4);
            // Patch all 3 64-bit FByteBulkData OffsetInFile fields & Mip[0] sizes
            Array.Copy(BitConverter.GetBytes((long)(newTexOff + 0x10A)), 0, texHeader, 0x102, 8);
            Array.Copy(BitConverter.GetBytes((long)(newTexOff + 0x122)), 0, texHeader, 0x11A, 8);
            Array.Copy(BitConverter.GetBytes(bc4Pixels.Length),          0, texHeader, 0x136, 4);
            Array.Copy(BitConverter.GetBytes(bc4Pixels.Length),          0, texHeader, 0x13A, 4);
            Array.Copy(BitConverter.GetBytes((long)(newTexOff + 0x14A)), 0, texHeader, 0x142, 8);

            byte[] texTail = new byte[8];
            Array.Copy(BitConverter.GetBytes(texW), 0, texTail, 0, 4);
            Array.Copy(BitConverter.GetBytes(texH), 0, texTail, 4, 4);
            int newTexSz = 0x14A + bc4Pixels.Length + 8;

            // 6. Export[2] CombinedReferencer (copied verbatim)
            int vanRefOff = (int)BitConverter.ToInt64(van, expOff + 144 + 56);
            int vanRefSz  = BitConverter.ToInt32(van, expOff + 144 + 52);
            int newRefOff = newTexOff + newTexSz;

            // 7. Patch Summary Header offsets & Export Table SerialSize/SerialOffset
            Array.Copy(BitConverter.GetBytes(newSwfOff),  0, newSummary, 0x08, 4); // TotalHeaderSize
            Array.Copy(BitConverter.GetBytes(newNameOff), 0, newSummary, 0x24, 4); // NameOffset
            Array.Copy(BitConverter.GetBytes(newExpOff),  0, newSummary, 0x30, 4); // ExportOffset
            Array.Copy(BitConverter.GetBytes(newImpOff),  0, newSummary, 0x3C, 4); // ImportOffset

            byte[] newExpTable = new byte[expBytesLen];
            Array.Copy(van, expOff, newExpTable, 0, expBytesLen);
            // Export[0]
            Array.Copy(BitConverter.GetBytes(newSwfSz),         0, newExpTable, 0 * 72 + 52, 4);
            Array.Copy(BitConverter.GetBytes((long)newSwfOff),  0, newExpTable, 0 * 72 + 56, 8);
            // Export[1]
            Array.Copy(BitConverter.GetBytes(newTexSz),         0, newExpTable, 1 * 72 + 52, 4);
            Array.Copy(BitConverter.GetBytes((long)newTexOff),  0, newExpTable, 1 * 72 + 56, 8);
            // Export[2]
            Array.Copy(BitConverter.GetBytes(vanRefSz),         0, newExpTable, 2 * 72 + 52, 4);
            Array.Copy(BitConverter.GetBytes((long)newRefOff),  0, newExpTable, 2 * 72 + 56, 8);

            // 8. Assemble final uncompressed 64-bit UPK
            int totalSize = newRefOff + vanRefSz;
            byte[] outPkg = new byte[totalSize];
            Buffer.BlockCopy(newSummary,   0, outPkg, 0,          newSummary.Length);
            Buffer.BlockCopy(newNameTable, 0, outPkg, newNameOff, newNameTable.Length);
            Buffer.BlockCopy(van, impOff,     outPkg, newImpOff,  impBytesLen);
            Buffer.BlockCopy(newExpTable,  0, outPkg, newExpOff,  expBytesLen);

            Buffer.BlockCopy(swfPrefix, 0, outPkg, newSwfOff,                       28);
            Buffer.BlockCopy(finalGfx,  0, outPkg, newSwfOff + 28,                  finalGfx.Length);
            Buffer.BlockCopy(swfTail,   0, outPkg, newSwfOff + 28 + finalGfx.Length, 8);

            Buffer.BlockCopy(texHeader, 0, outPkg, newTexOff,                        0x14A);
            Buffer.BlockCopy(bc4Pixels, 0, outPkg, newTexOff + 0x14A,                bc4Pixels.Length);
            Buffer.BlockCopy(texTail,   0, outPkg, newTexOff + 0x14A + bc4Pixels.Length, 8);

            Buffer.BlockCopy(van, vanRefOff, outPkg, newRefOff, vanRefSz);

            string outDir = Path.GetDirectoryName(Path.GetFullPath(outKorXxxPath));
            if (!string.IsNullOrEmpty(outDir)) Directory.CreateDirectory(outDir);
            File.WriteAllBytes(outKorXxxPath, outPkg);
        }

        // =========================================================================
        // 4. DefineFont3 Glyph Extractor & Localization QA Validator
        // =========================================================================

        public static HashSet<char> ExtractGfxGlyphs(byte[] gfx)
        {
            var glyphs = new HashSet<char>();
            if (gfx.Length < 12 || gfx[0] != 'G' || gfx[1] != 'F' || gfx[2] != 'X')
                throw new InvalidDataException("Not a valid GFX SWF blob");

            int sz = BitConverter.ToInt32(gfx, 4);
            int p = 8;
            int nbits = (gfx[p] >> 3) & 0x1F;
            p += (5 + 4 * nbits + 7) / 8 + 4;
            int end = Math.Min(gfx.Length, sz);

            while (p + 2 <= end)
            {
                ushort tc = BitConverter.ToUInt16(gfx, p);
                p += 2;
                int tagType = tc >> 6;
                int tagLen = tc & 0x3F;
                if (tagLen == 0x3F) { if (p + 4 > end) break; tagLen = BitConverter.ToInt32(gfx, p); p += 4; }
                if (tagType == 75)
                {
                    int q = p + 2;
                    byte flags = gfx[q++]; q++;
                    byte nl = gfx[q++]; q += nl;
                    ushort numG = BitConverter.ToUInt16(gfx, q); q += 2;
                    bool wideOff = (flags & 0x08) != 0;
                    bool wideCodes = (flags & 0x04) != 0;
                    int ct = (!wideOff && numG > 1 && BitConverter.ToUInt16(gfx, q) == 0 && BitConverter.ToUInt16(gfx, q + 2) == 4)
                        ? q + 4
                        : q + (int)(wideOff ? BitConverter.ToUInt32(gfx, q + numG * 4) : BitConverter.ToUInt16(gfx, q + numG * 2));
                    for (int i = 0; i < numG; i++)
                        glyphs.Add(wideCodes ? (char)BitConverter.ToUInt16(gfx, ct + i * 2) : (char)gfx[ct + i]);
                }
                p += tagLen;
                if (tagType == 0) break;
            }
            return glyphs;
        }

        public static Dictionary<string, Dictionary<string, string>> ParseIniSections(string text)
        {
            var result = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            string curSec = "";
            foreach (string rawLine in text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None))
            {
                string t = rawLine.Trim();
                if (t.Length == 0 || t.StartsWith(";")) continue;
                if (t.StartsWith("[") && t.EndsWith("]"))
                {
                    curSec = t.Substring(1, t.Length - 2);
                    if (!result.ContainsKey(curSec))
                        result[curSec] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    continue;
                }
                int eq = rawLine.IndexOf('=');
                if (eq > 0)
                {
                    if (!result.ContainsKey(curSec))
                        result[curSec] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    result[curSec][rawLine.Substring(0, eq).Trim()] = rawLine.Substring(eq + 1);
                }
            }
            return result;
        }

        private static readonly Regex TagRegex = new Regex(@"(\[[A-Za-z0-9_+,]+\]|%(?:\d+\$)?[-+#0]*(?:\d+|\*)?(?:\.(?:\d+|\*))?(?:hh|h|ll|l|j|z|t|L)?[diuoxXfFeEgGaAcspn])", RegexOptions.Compiled);

        private static Dictionary<string, int> ExtractTags(string s)
        {
            var map = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (Match m in TagRegex.Matches(s))
            {
                string val = m.Value;
                if (!map.ContainsKey(val)) map[val] = 0;
                map[val]++;
            }
            return map;
        }

        public static List<ValidationIssue> ValidatePair(string fileName, string engText, string korText, HashSet<char> fontGlyphs)
        {
            var issues = new List<ValidationIssue>();
            var engSecs = ParseIniSections(engText);
            var korSecs = ParseIniSections(korText);
            var missingGlyphCounts = new Dictionary<char, int>();
            var missingGlyphSample = new Dictionary<char, string>();

            foreach (var secKv in korSecs)
            {
                string sec = secKv.Key;
                foreach (var kv in secKv.Value)
                {
                    string k = kv.Key, v = kv.Value;
                    if (v.IndexOf('\uFFFD') >= 0)
                    {
                        issues.Add(new ValidationIssue {
                            Severity = "ERROR", File = fileName, Section = sec, Key = k,
                            Message = "Encoding corruption (U+FFFD) in value"
                        });
                    }
                    if (fontGlyphs != null)
                    {
                        foreach (char c in v)
                        {
                            if (c < 32) continue;
                            if (!fontGlyphs.Contains(c))
                            {
                                if (!missingGlyphCounts.ContainsKey(c))
                                {
                                    missingGlyphCounts[c] = 0;
                                    missingGlyphSample[c] = "[" + sec + "] " + k;
                                }
                                missingGlyphCounts[c]++;
                            }
                        }
                    }
                    if (engSecs.ContainsKey(sec) && engSecs[sec].ContainsKey(k))
                    {
                        var eTags = ExtractTags(engSecs[sec][k]);
                        var kTags = ExtractTags(v);
                        foreach (var et in eTags)
                        {
                            int kc = kTags.ContainsKey(et.Key) ? kTags[et.Key] : 0;
                            if (kc != et.Value)
                            {
                                issues.Add(new ValidationIssue {
                                    Severity = "WARN", File = fileName, Section = sec, Key = k,
                                    Message = string.Format("Tag mismatch for {0}: EN={1}, KO={2}", et.Key, et.Value, kc)
                                });
                            }
                        }
                    }
                }
            }
            foreach (var mg in missingGlyphCounts)
            {
                issues.Add(new ValidationIssue {
                    Severity = "ERROR", File = fileName, Section = "-", Key = missingGlyphSample[mg.Key],
                    Message = string.Format("Missing font glyph U+{0:X4} '{1}' (used {2} times)", (int)mg.Key, mg.Key, mg.Value)
                });
            }
            return issues;
        }

        // =========================================================================
        // 5. Dynamic INI Override Applier (Zero-Original-Bytes Runtime Assembly)
        // =========================================================================

        private static readonly Regex PureBtnRx = new Regex(@"^""?(\[[^\]]+\]|\s|\+|,|/|->)+""?$", RegexOptions.Compiled);
        private static readonly Regex TimingRx  = new Regex(@"^(\d+,\d+,)", RegexOptions.Compiled);

        public static string ApplyIniOverridesToString(
            string engContent,
            Dictionary<string, Dictionary<string, string>> overrides,
            out int appliedCount,
            bool setAgoraLangKor = false)
        {
            string eol = engContent.Contains("\r\n") ? "\r\n" : "\n";
            string[] engLines = (engContent ?? "").Replace("\r\n", "\n").Replace("\r", "\n").Split('\n');
            int lineCount = engLines.Length;
            bool trailingNewline = (lineCount > 0 && engLines[lineCount - 1].Length == 0);
            if (trailingNewline) lineCount--;

            var outLines = new List<string>(lineCount);
            string curSec = "";
            appliedCount = 0;

            for (int i = 0; i < lineCount; i++)
            {
                string line = engLines[i];
                string t = line.Trim();
                if (t.StartsWith("[") && t.EndsWith("]"))
                {
                    curSec = t.Substring(1, t.Length - 2);
                    outLines.Add(line);
                    continue;
                }
                if (t.Length == 0 || t.StartsWith(";"))
                {
                    outLines.Add(line);
                    continue;
                }
                int eq = line.IndexOf('=');
                if (eq <= 0)
                {
                    outLines.Add(line);
                    continue;
                }
                string k = line.Substring(0, eq).Trim();
                string origVal = line.Substring(eq + 1);

                if (setAgoraLangKor && curSec.Equals("Agora", StringComparison.OrdinalIgnoreCase) && k.Equals("Language", StringComparison.OrdinalIgnoreCase))
                {
                    outLines.Add(line.Substring(0, eq + 1) + "kor");
                    continue;
                }

                Dictionary<string, string> secMap;
                string newVal;
                if (overrides != null && overrides.TryGetValue(curSec, out secMap) && secMap.TryGetValue(k, out newVal))
                {
                    if (PureBtnRx.IsMatch(origVal.Trim()))
                    {
                        outLines.Add(line);
                        continue;
                    }
                    // Preserve subtitle frame timing prefix if original has it and override omitted it
                    var tm = TimingRx.Match(origVal);
                    if (tm.Success && !TimingRx.IsMatch(newVal))
                        newVal = tm.Groups[1].Value + newVal;

                    outLines.Add(line.Substring(0, eq + 1) + newVal);
                    appliedCount++;
                }
                else
                {
                    outLines.Add(line);
                }
            }

            string res = string.Join(eol, outLines.ToArray());
            if (trailingNewline) res += eol;
            return res;
        }
    }
}
