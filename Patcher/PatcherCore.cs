// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Injustice2KorTools;
using Microsoft.Win32;

namespace Injustice2KorPatcher
{
    public enum PatchInstallState
    {
        InvalidPath,
        Vanilla,
        Installed
    }

    public class PatchStatusInfo
    {
        public PatchInstallState State;
        public string GameDir;
        public int AddedFileCount;
        public bool HasVanillaBackup;
        public bool HasFontPackage;
        public bool HasProxyDll;
        public string InstalledVersion;
        public string Summary;
    }

    public class PayloadMeta
    {
        public string Version = "1.0.0";
        public string BuildDate = "";
        public string FontSummary = "Noto Sans KR SemiBold (4096x2048 PF_BC4 GPU 아틀라스, 2,541자)";
        public string TranslationSummary = "본편 + DLC 통합 45,780건 (기존 한글화 복원 베이스라인)";
        public int PayloadFileCount = 0;
        public long PayloadUncompressedBytes = 0;
    }

    internal class FontV2Meta
    {
        public int TexWidth { get; set; }
        public int TexHeight { get; set; }
        public int GlyphCount { get; set; }
        public string SwfFontName { get; set; }
        public string FontFamily { get; set; }
        public string FontWeight { get; set; }
    }

    public static class PatcherCore
    {
        public const string LaunchOption = "-LANGUAGEFORCOOKING=kor";
        public const string SteamAppId = "627270";
        public const string PayloadResourceName = "PatchPayload.zip";
        public const string MetaResourceName = "PatchMeta.txt";

        private const string BackupIniRel = @"Config\Coalesced.ini.vanilla_bak";
        private const string StateFileName = "korean_patch_installed_files.txt";
        private const string VersionFileName = "korean_patch_version.txt";

        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);
        private static readonly string[] LocFileNames = new[] {
            "DCF2Billboards", "DCF2Game", "Descriptions", "QLOCStrings", "UnrealEd"
        };

        public static PayloadMeta GetPayloadMeta()
        {
            var meta = new PayloadMeta();
            var asm = Assembly.GetExecutingAssembly();
            using (var s = asm.GetManifestResourceStream(MetaResourceName))
            {
                if (s != null)
                {
                    using (var sr = new StreamReader(s, Encoding.UTF8))
                    {
                        string line;
                        while ((line = sr.ReadLine()) != null)
                        {
                            int eq = line.IndexOf('=');
                            if (eq <= 0) continue;
                            string k = line.Substring(0, eq).Trim();
                            string v = line.Substring(eq + 1).Trim();
                            if (k == "Version") meta.Version = v;
                            else if (k == "BuildDate") meta.BuildDate = v;
                            else if (k == "FontSummary") meta.FontSummary = v;
                            else if (k == "TranslationSummary") meta.TranslationSummary = v;
                        }
                    }
                }
            }

            using (var zs = asm.GetManifestResourceStream(PayloadResourceName))
            {
                if (zs != null)
                {
                    using (var zip = new ZipArchive(zs, ZipArchiveMode.Read))
                    {
                        int count = 0;
                        long bytes = 0;
                        foreach (var e in zip.Entries)
                        {
                            if (string.IsNullOrEmpty(e.Name)) continue;
                            count++;
                            bytes += e.Length;
                        }
                        meta.PayloadFileCount = count;
                        meta.PayloadUncompressedBytes = bytes;
                    }
                }
            }
            return meta;
        }

        public static string DetectInjustice2Dir()
        {
            var steamRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
                {
                    var v = k != null ? k.GetValue("SteamPath") as string : null;
                    if (!string.IsNullOrEmpty(v)) steamRoots.Add(v.Replace('/', '\\'));
                }
            }
            catch { }

            foreach (string regPath in new[] { @"SOFTWARE\WOW6432Node\Valve\Steam", @"SOFTWARE\Valve\Steam" })
            {
                try
                {
                    using (var k = Registry.LocalMachine.OpenSubKey(regPath))
                    {
                        var v = k != null ? k.GetValue("InstallPath") as string : null;
                        if (!string.IsNullOrEmpty(v)) steamRoots.Add(v.Replace('/', '\\'));
                    }
                }
                catch { }
            }

            foreach (string drive in new[] { "C:", "D:", "E:", "F:" })
            {
                string p1 = drive + @"\Program Files (x86)\Steam";
                string p2 = drive + @"\SteamLibrary";
                if (Directory.Exists(p1)) steamRoots.Add(p1);
                if (Directory.Exists(p2)) steamRoots.Add(p2);
            }

            var libraries = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string root in steamRoots)
            {
                libraries.Add(root);
                string vdf = Path.Combine(root, @"steamapps\libraryfolders.vdf");
                if (File.Exists(vdf))
                {
                    try
                    {
                        string text = File.ReadAllText(vdf, Encoding.UTF8);
                        foreach (Match m in Regex.Matches(text, "\"path\"\\s+\"([^\"]+)\""))
                        {
                            string lib = m.Groups[1].Value.Replace(@"\\", @"\");
                            if (Directory.Exists(lib)) libraries.Add(lib);
                        }
                    }
                    catch { }
                }
            }

            foreach (string lib in libraries)
            {
                string acf = Path.Combine(lib, @"steamapps\appmanifest_" + SteamAppId + ".acf");
                if (File.Exists(acf))
                {
                    try
                    {
                        string text = File.ReadAllText(acf, Encoding.UTF8);
                        var m = Regex.Match(text, "\"installdir\"\\s+\"([^\"]+)\"");
                        if (m.Success)
                        {
                            string candidate = Path.Combine(lib, @"steamapps\common\" + m.Groups[1].Value);
                            if (ResolveGameDir(candidate) != null) return candidate;
                        }
                    }
                    catch { }
                }

                foreach (string folderName in new[] { "Injustice2", "Injustice 2" })
                {
                    string candidate = Path.Combine(lib, @"steamapps\common\" + folderName);
                    if (ResolveGameDir(candidate) != null) return candidate;
                }
            }
            return null;
        }

        public static string ResolveGameDir(string inputDir)
        {
            if (string.IsNullOrWhiteSpace(inputDir)) return null;
            string dir = inputDir.Trim().TrimEnd('\\', '/');
            if (!Directory.Exists(dir)) return null;

            if (File.Exists(Path.Combine(dir, @"Config\Coalesced.ini")) &&
                File.Exists(Path.Combine(dir, @"Binaries\Retail\Injustice2.exe")))
                return dir;

            // Handle if user selected Binaries\Retail directly
            string parent = Path.GetFullPath(Path.Combine(dir, @"..\.."));
            if (File.Exists(Path.Combine(parent, @"Config\Coalesced.ini")) &&
                File.Exists(Path.Combine(parent, @"Binaries\Retail\Injustice2.exe")))
                return parent;

            return null;
        }

        public static PatchStatusInfo GetStatus(string inputDir)
        {
            string gameDir = ResolveGameDir(inputDir);
            if (gameDir == null)
            {
                return new PatchStatusInfo
                {
                    State = PatchInstallState.InvalidPath,
                    Summary = "유효한 인저스티스 2 게임 폴더(Injustice2)를 선택하세요."
                };
            }

            string stateFile = Path.Combine(gameDir, StateFileName);
            string bakFile = Path.Combine(gameDir, BackupIniRel);
            string fontFile = Path.Combine(gameDir, @"Asset\ui_c_inGameFonts_kor.xxx");
            string proxyFile = Path.Combine(gameDir, @"Binaries\Retail\dinput8.dll");
            string verFile = Path.Combine(gameDir, VersionFileName);

            bool hasBackup = File.Exists(bakFile);
            bool hasFont = File.Exists(fontFile);
            bool hasProxy = File.Exists(proxyFile);
            string installedVer = null;
            try { if (File.Exists(verFile)) installedVer = File.ReadAllText(verFile, Encoding.UTF8).Trim(); } catch { }

            if (File.Exists(stateFile))
            {
                int count = 0;
                try { count = ReadNonEmptyLines(stateFile).Count; } catch { }
                var parts = new List<string>();
                if (!string.IsNullOrEmpty(installedVer)) parts.Add(installedVer);
                if (count > 0) parts.Add(string.Format("추가 파일 {0}개", count));
                parts.Add("프록시 " + (hasProxy ? "적용됨" : "없음"));
                parts.Add("순정 백업 " + (hasBackup ? "보존됨" : "없음"));
                return new PatchStatusInfo
                {
                    State = PatchInstallState.Installed,
                    GameDir = gameDir,
                    AddedFileCount = count,
                    HasVanillaBackup = hasBackup,
                    HasFontPackage = hasFont,
                    HasProxyDll = hasProxy,
                    InstalledVersion = installedVer,
                    Summary = string.Format("한글 패치 설치됨 ({0})", string.Join(" | ", parts.ToArray()))
                };
            }

            if (hasFont || hasProxy)
            {
                return new PatchStatusInfo
                {
                    State = PatchInstallState.Installed,
                    GameDir = gameDir,
                    HasVanillaBackup = hasBackup,
                    HasFontPackage = hasFont,
                    HasProxyDll = hasProxy,
                    Summary = "한글 패치 파일이 감지됨 (업데이트 설치 권장)"
                };
            }

            return new PatchStatusInfo
            {
                State = PatchInstallState.Vanilla,
                GameDir = gameDir,
                HasVanillaBackup = hasBackup,
                Summary = "영문 순정 상태 (한글 패치 미설치)"
            };
        }

        private static byte[] ReadZipBytes(ZipArchive zip, string entryPath)
        {
            var e = zip.GetEntry(entryPath) ?? zip.GetEntry(entryPath.Replace('/', '\\'));
            if (e == null) throw new FileNotFoundException("내장 동적 패치 리소스를 찾을 수 없습니다: " + entryPath);
            using (var s = e.Open())
            using (var ms = new MemoryStream())
            {
                s.CopyTo(ms);
                return ms.ToArray();
            }
        }

        private static string ReadZipUtf8(ZipArchive zip, string entryPath)
        {
            return Utf8NoBom.GetString(ReadZipBytes(zip, entryPath));
        }

        private static Dictionary<string, Dictionary<string, string>> ParseOverrideJson(string jsonText)
        {
            var map = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(jsonText)) return map;
            var ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            var rootObj = ser.Deserialize<Dictionary<string, object>>(jsonText);
            if (rootObj == null) return map;
            foreach (var secKv in rootObj)
            {
                var sub = secKv.Value as Dictionary<string, object>;
                if (sub == null) continue;
                var secDict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var kv in sub)
                    secDict[kv.Key] = kv.Value != null ? kv.Value.ToString() : "";
                map[secKv.Key] = secDict;
            }
            return map;
        }

        /// <summary>
        /// Zero-Original-Bytes Dynamic Patcher for Injustice 2:
        /// Never modifies Injustice2.exe, ContentValidationData.txt, or X64TOC.txt.
        /// Deploys a non-invasive dinput8.dll proxy + dynamically assembled Coalesced.ini,
        /// Localization\Coalesced.KOR, and Asset\ui_c_inGameFonts_kor.xxx from user's vanilla files.
        /// </summary>
        public static void Install(string inputDir, Action<string> log, Action<int> progress)
        {
            string gameDir = ResolveGameDir(inputDir);
            if (gameDir == null)
                throw new DirectoryNotFoundException("유효한 인저스티스 2 게임 폴더를 찾을 수 없습니다.");

            string exePath = Path.Combine(gameDir, @"Binaries\Retail\Injustice2.exe");
            string oodlePath = Path.Combine(gameDir, @"Binaries\Retail\oo2core_4_win64.dll");
            string proxyDstPath = Path.Combine(gameDir, @"Binaries\Retail\dinput8.dll");
            string iniPath = Path.Combine(gameDir, @"Config\Coalesced.ini");
            string bakPath = Path.Combine(gameDir, BackupIniRel);
            string engCoalescedPath = Path.Combine(gameDir, @"Localization\Coalesced.ENG");
            string korCoalescedPath = Path.Combine(gameDir, @"Localization\Coalesced.KOR");
            string engFontPath = Path.Combine(gameDir, @"Asset\ui_c_inGameFonts.xxx");
            string korFontPath = Path.Combine(gameDir, @"Asset\ui_c_inGameFonts_kor.xxx");
            string statePath = Path.Combine(gameDir, StateFileName);
            string verPath = Path.Combine(gameDir, VersionFileName);

            if (!File.Exists(exePath)) throw new FileNotFoundException("순정 Binaries\\Retail\\Injustice2.exe를 찾을 수 없습니다.", exePath);
            if (!File.Exists(oodlePath)) throw new FileNotFoundException("순정 Binaries\\Retail\\oo2core_4_win64.dll을 찾을 수 없습니다.", oodlePath);
            if (!File.Exists(engCoalescedPath)) throw new FileNotFoundException("순정 Localization\\Coalesced.ENG를 찾을 수 없습니다.", engCoalescedPath);
            if (!File.Exists(engFontPath)) throw new FileNotFoundException("순정 Asset\\ui_c_inGameFonts.xxx를 찾을 수 없습니다.", engFontPath);

            if (log != null) log("대상 폴더: " + gameDir);
            if (progress != null) progress(5);

            // 1. Preserve original vanilla Coalesced.ini backup
            if (!File.Exists(bakPath))
            {
                File.Copy(iniPath, bakPath, false);
                if (log != null) log("[1/6] 순정 Config\\Coalesced.ini -> Coalesced.ini.vanilla_bak 백업 완료");
            }
            else
            {
                if (log != null) log("[1/6] 기존 순정 백업(Coalesced.ini.vanilla_bak) 유지됨");
            }

            // 2. Dynamically extract AES-256 key from user's own Injustice2.exe
            if (log != null) log("[2/6] 사용자 Injustice2.exe에서 동적 AES-256 테이블 확인 중...");
            Injustice2Core.InitAesKeyFromExe(exePath, bakPath);
            if (progress != null) progress(15);

            var addedFiles = new List<string>();
            var asm = Assembly.GetExecutingAssembly();
            using (var zs = asm.GetManifestResourceStream(PayloadResourceName))
            {
                if (zs == null) throw new InvalidOperationException("내장 동적 패치 데이터(PatchPayload.zip)를 찾을 수 없습니다.");

                using (var zip = new ZipArchive(zs, ZipArchiveMode.Read))
                {
                    var ser = new JavaScriptSerializer();
                    var fontMeta = ser.Deserialize<FontV2Meta>(ReadZipUtf8(zip, "font/ui_c_inGameFonts_kor_v2_meta.json"));
                    string swfFontName = string.IsNullOrEmpty(fontMeta.SwfFontName) ? "Injustice2Kor" : fontMeta.SwfFontName;

                    // 3. Deploy non-invasive dinput8.dll proxy (leaves Injustice2.exe, ContentValidationData.txt, X64TOC.txt 100% vanilla)
                    if (log != null) log("[3/6] 비침습 무결성 우회 프록시(Binaries\\Retail\\dinput8.dll) 배치 중...");
                    byte[] proxyBytes = ReadZipBytes(zip, "proxy/dinput8.dll");
                    File.WriteAllBytes(proxyDstPath, proxyBytes);
                    addedFiles.Add(@"Binaries\Retail\dinput8.dll");
                    if (log != null) log(string.Format("  배치 완료: Binaries\\Retail\\dinput8.dll ({0:N0} bytes) — Injustice2.exe 무변조 유지", proxyBytes.Length));
                    if (progress != null) progress(25);

                    // 4. Dynamically patch Config\Coalesced.ini from vanilla backup
                    if (log != null) log("[4/6] Config\\Coalesced.ini에 [KnownLanguages] KOR=ENG 및 [GFxFonts.kor] 동적 적용 중...");
                    var cfgEntries = Injustice2Core.UnpackCoalesced(bakPath);
                    bool patchedEngine = false;
                    foreach (var ce in cfgEntries)
                    {
                        if (ce.Path.EndsWith("DCF2Engine.ini", StringComparison.OrdinalIgnoreCase))
                        {
                            ce.Content = Injustice2Core.PatchEngineIniForKor(ce.Content, swfFontName, "ui_c_inGameFonts_kor.gfx");
                            patchedEngine = true;
                            break;
                        }
                    }
                    if (!patchedEngine)
                        throw new InvalidOperationException("Coalesced.ini 내부에서 DCF2Engine.ini를 찾을 수 없습니다.");
                    Injustice2Core.PackCoalesced(iniPath, cfgEntries);
                    if (log != null) log(string.Format("  생성 완료: Config\\Coalesced.ini ({0:N0} bytes)", new FileInfo(iniPath).Length));
                    if (progress != null) progress(40);

                    // 5. Dynamically assemble Localization\Coalesced.KOR from user's Coalesced.ENG + embedded overrides
                    if (log != null) log("[5/6] 순정 Coalesced.ENG 기반 Localization\\Coalesced.KOR 동적 조립 중...");
                    var engEntries = Injustice2Core.UnpackCoalesced(engCoalescedPath);
                    var engMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var ee in engEntries) engMap[ee.Path] = ee.Content;

                    var korEntries = new List<CoalescedEntry>();
                    int totalApplied = 0;
                    foreach (string baseName in LocFileNames)
                    {
                        string engKey = @"$LocalizationDir$\eng\" + baseName + ".eng";
                        string korKey = @"$LocalizationDir$\kor\" + baseName + ".kor";
                        if (!engMap.ContainsKey(engKey)) continue;

                        string ovJson = ReadZipUtf8(zip, "translation/" + baseName + ".json");
                        var ovDict = ParseOverrideJson(ovJson);
                        int applied;
                        string korTxt = Injustice2Core.ApplyIniOverridesToString(
                            engMap[engKey], ovDict, out applied,
                            baseName.Equals("DCF2Game", StringComparison.OrdinalIgnoreCase));
                        totalApplied += applied;
                        korEntries.Add(new CoalescedEntry { Path = korKey, Content = korTxt, IsUnicode = true });
                    }
                    Injustice2Core.PackCoalesced(korCoalescedPath, korEntries);
                    addedFiles.Add(@"Localization\Coalesced.KOR");
                    if (log != null) log(string.Format("  생성 완료: Localization\\Coalesced.KOR ({0:N0} bytes, 번역 {1:N0}건 적용)", new FileInfo(korCoalescedPath).Length, totalApplied));
                    if (progress != null) progress(75);

                    // 6. Dynamically assemble Font v2 GPU Texture Atlas Asset\ui_c_inGameFonts_kor.xxx
                    if (log != null) log("[6/6] 순정 폰트 컨테이너 + 정품 Oodle DLL 기반 Font v2 GPU 아틀라스 동적 조립 중...");
                    byte[] gfxBytes = ReadZipBytes(zip, "font/ui_c_inGameFonts_kor_v2.gfx");
                    byte[] bc4Bytes = ReadZipBytes(zip, "font/ui_c_inGameFonts_kor_v2.bc4");

                    Injustice2Core.BuildKorFontPackageV2(engFontPath, oodlePath, gfxBytes, bc4Bytes, fontMeta.TexWidth, fontMeta.TexHeight, korFontPath);
                    addedFiles.Add(@"Asset\ui_c_inGameFonts_kor.xxx");
                    if (log != null) log(string.Format("  생성 완료: Asset\\ui_c_inGameFonts_kor.xxx ({0:N0} bytes, {1}x{2} PF_BC4, {3:N0}자)",
                        new FileInfo(korFontPath).Length, fontMeta.TexWidth, fontMeta.TexHeight, fontMeta.GlyphCount));
                    if (progress != null) progress(95);
                }
            }

            // 7. Save state & version manifest
            addedFiles.Add(VersionFileName);
            var meta = GetPayloadMeta();
            File.WriteAllText(verPath, string.Format("v{0} ({1})", meta.Version, meta.BuildDate), Utf8NoBom);
            File.WriteAllLines(statePath, addedFiles.ToArray(), Utf8NoBom);

            if (progress != null) progress(100);
            if (log != null)
            {
                log("------------------------------------------------------------");
                log(string.Format("[완료] 인저스티스 2 현대화 한글 패치 v{0} 설치 완료! (추가 파일 {1}개)", meta.Version, addedFiles.Count));
                log("Steam 시작 옵션에 '" + LaunchOption + "' 을 설정한 뒤 게임을 실행하세요.");
            }
        }

        public static void Uninstall(string inputDir, Action<string> log, Action<int> progress)
        {
            string gameDir = ResolveGameDir(inputDir);
            if (gameDir == null)
                throw new DirectoryNotFoundException("유효한 인저스티스 2 게임 폴더를 찾을 수 없습니다.");

            string iniPath = Path.Combine(gameDir, @"Config\Coalesced.ini");
            string bakPath = Path.Combine(gameDir, BackupIniRel);
            string statePath = Path.Combine(gameDir, StateFileName);
            string verPath = Path.Combine(gameDir, VersionFileName);

            if (log != null) log("순정 복원 대상: " + gameDir);
            if (progress != null) progress(10);

            int removed = 0;
            if (File.Exists(statePath))
            {
                var files = ReadNonEmptyLines(statePath);
                int idx = 0;
                foreach (string rel in files)
                {
                    string target = Path.Combine(gameDir, rel);
                    if (File.Exists(target))
                    {
                        File.Delete(target);
                        removed++;
                        if (log != null) log("  삭제: " + rel);
                    }
                    idx++;
                    if (progress != null) progress(10 + (idx * 65) / Math.Max(1, files.Count));
                }
                File.Delete(statePath);
            }
            else
            {
                foreach (string rel in new[] { @"Binaries\Retail\dinput8.dll", @"Asset\ui_c_inGameFonts_kor.xxx", @"Localization\Coalesced.KOR", VersionFileName })
                {
                    string p = Path.Combine(gameDir, rel);
                    if (File.Exists(p))
                    {
                        File.Delete(p);
                        removed++;
                        if (log != null) log("  삭제: " + rel);
                    }
                }
            }

            if (File.Exists(verPath)) File.Delete(verPath);
            string proxyLog = Path.Combine(gameDir, @"Binaries\Retail\dinput8_kor.log");
            if (File.Exists(proxyLog)) File.Delete(proxyLog);
            if (progress != null) progress(85);

            if (File.Exists(bakPath))
            {
                File.Copy(bakPath, iniPath, true);
                File.Delete(bakPath);
                if (log != null) log("[복원] 순정 Config\\Coalesced.ini 복원 완료!");
            }
            else
            {
                if (log != null) log("[주의] Coalesced.ini.vanilla_bak 백업이 없습니다. Steam '게임 파일 무결성 검사'를 권장합니다.");
            }

            if (progress != null) progress(100);
            if (log != null)
            {
                log("------------------------------------------------------------");
                log(string.Format("[완료] 영문 순정 상태로 100% 복원되었습니다. (추가 파일 {0}개 제거됨)", removed));
            }
        }

        private static List<string> ReadNonEmptyLines(string path)
        {
            var list = new List<string>();
            foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
            {
                string t = line.Trim();
                if (!string.IsNullOrEmpty(t)) list.Add(t);
            }
            return list;
        }
    }
}
