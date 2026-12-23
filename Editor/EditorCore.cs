// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Injustice2KorTools;

namespace Injustice2KorEditor
{
    public class TranslationEntry
    {
        public int Index;
        public string SourceFile;       // DCF2Billboards, DCF2Game, Descriptions, QLOCStrings, UnrealEd
        public string Category;
        public string Section;
        public string Key;
        public string TimingPrefix;     // e.g. "4993,5005," (locked from editing)
        public bool WasQuoted;
        public string English;          // Raw single-line with \n escapes (no outer quotes, no timing prefix)
        public string BaseKorean;       // Baseline translation before user override (for Revert)
        public string SavedKorean;      // Value currently persisted on disk
        public string CurrentKorean;    // Live edited value
        public bool HasSavedUserOverride;
        public string ValidationSeverity; // "", "WARN", "ERROR"
        public string ValidationMessage;

        public bool IsDirty { get { return CurrentKorean != SavedKorean; } }
        public bool IsModifiedFromBase { get { return CurrentKorean != BaseKorean; } }

        public string UniqueId { get { return SourceFile + "\t" + Section + "\t" + Key; } }
    }

    public static class EditorCore
    {
        public static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);
        public static readonly UTF8Encoding Utf8Bom = new UTF8Encoding(true);

        public static readonly string[] LocalizationFiles = new string[]
        {
            "DCF2Billboards",
            "DCF2Game",
            "Descriptions",
            "QLOCStrings",
            "UnrealEd"
        };

        private static readonly Regex PureButtonSeqRx = new Regex(@"^""?(\[[^\]]+\]|\s|\+|,|/|->)+""?$", RegexOptions.Compiled);
        private static readonly Regex TimingPrefixRx = new Regex(@"^(\d+,\d+,)(.*)$", RegexOptions.Compiled);
        private static readonly Regex PrintfRx = new Regex(@"%(?:\d+\$)?[-+#0]*(?:\d+|\*)?(?:\.(?:\d+|\*))?(?:hh|h|ll|l|j|z|t|L)?[diuoxXfFeEgGaAcspn]", RegexOptions.Compiled);
        private static readonly Regex BracketTagRx = new Regex(@"\[[A-Za-z0-9_+,]+\]", RegexOptions.Compiled);

        public static readonly string[] CategoryList = new string[]
        {
            "전체",
            "★ 수정됨 (사용자 변경)",
            "⚠ 경고 / 오류 있음",
            "스토리 / 시네마틱 자막",
            "캐릭터 엔딩 (멀티버스)",
            "UI / 메뉴 / 설정 / 온라인",
            "멀티버스 / 포털 / 래더 / 챌린지",
            "기술표 / 튜토리얼 / 연습",
            "장비 / 인벤토리 / 언락"
        };

        public static string FindProjectRoot()
        {
            string dir = AppDomain.CurrentDomain.BaseDirectory;
            for (int i = 0; i < 6 && !string.IsNullOrEmpty(dir); i++)
            {
                string check = Path.Combine(dir, @"Workspace\Localization\eng\DCF2Game.eng");
                if (File.Exists(check)) return dir;
                dir = Path.GetDirectoryName(dir.TrimEnd('\\', '/'));
            }
            string cwd = Directory.GetCurrentDirectory();
            if (File.Exists(Path.Combine(cwd, @"Workspace\Localization\eng\DCF2Game.eng")))
                return cwd;
            return null;
        }

        public static HashSet<char> LoadFontGlyphs(string root, out string fontSourceName)
        {
            string v2Gfx = Path.Combine(root, @"Workspace\Font\ui_c_inGameFonts_kor_v2.gfx");
            if (File.Exists(v2Gfx))
            {
                fontSourceName = "Font v2 (Noto Sans KR, ui_c_inGameFonts_kor_v2.gfx)";
                return Injustice2Core.ExtractGfxGlyphs(File.ReadAllBytes(v2Gfx));
            }
            fontSourceName = "(폰트 없음)";
            return new HashSet<char>();
        }

        public static string ClassifyCategory(string sourceFile, string section)
        {
            if (!sourceFile.Equals("DCF2Game", StringComparison.OrdinalIgnoreCase))
            {
                return "UI / 메뉴 / 설정 / 온라인";
            }

            if (section.StartsWith("DC2_", StringComparison.OrdinalIgnoreCase) ||
                section.StartsWith("CINE_DC2_", StringComparison.OrdinalIgnoreCase) ||
                section.Equals("Story", StringComparison.OrdinalIgnoreCase) ||
                section.Equals("MultiverseIntro", StringComparison.OrdinalIgnoreCase))
            {
                return "스토리 / 시네마틱 자막";
            }

            if (section.StartsWith("Ending_", StringComparison.OrdinalIgnoreCase))
            {
                return "캐릭터 엔딩 (멀티버스)";
            }

            if (section.StartsWith("Movelist", StringComparison.OrdinalIgnoreCase) ||
                section.Equals("Training", StringComparison.OrdinalIgnoreCase) ||
                section.StartsWith("Tutorial", StringComparison.OrdinalIgnoreCase) ||
                section.Equals("Practice", StringComparison.OrdinalIgnoreCase) ||
                section.StartsWith("Gameplay", StringComparison.OrdinalIgnoreCase) ||
                section.Equals("EndofRound", StringComparison.OrdinalIgnoreCase) ||
                section.Equals("Recording", StringComparison.OrdinalIgnoreCase))
            {
                return "기술표 / 튜토리얼 / 연습";
            }

            if (section.StartsWith("Portal", StringComparison.OrdinalIgnoreCase) ||
                section.StartsWith("Ladder", StringComparison.OrdinalIgnoreCase) ||
                section.StartsWith("GroupBattle", StringComparison.OrdinalIgnoreCase) ||
                section.StartsWith("Challenge", StringComparison.OrdinalIgnoreCase) ||
                section.StartsWith("Modifier", StringComparison.OrdinalIgnoreCase) ||
                section.StartsWith("AIFighter", StringComparison.OrdinalIgnoreCase) ||
                section.Equals("TestYourLuck", StringComparison.OrdinalIgnoreCase))
            {
                return "멀티버스 / 포털 / 래더 / 챌린지";
            }

            if (section.StartsWith("Inventory", StringComparison.OrdinalIgnoreCase) ||
                section.StartsWith("Gear", StringComparison.OrdinalIgnoreCase) ||
                section.StartsWith("CAP.", StringComparison.OrdinalIgnoreCase) ||
                section.StartsWith("Loot", StringComparison.OrdinalIgnoreCase) ||
                section.StartsWith("Unlock", StringComparison.OrdinalIgnoreCase) ||
                section.StartsWith("ProgressionRewards", StringComparison.OrdinalIgnoreCase) ||
                section.StartsWith("Reward", StringComparison.OrdinalIgnoreCase))
            {
                return "장비 / 인벤토리 / 언락";
            }

            return "UI / 메뉴 / 설정 / 온라인";
        }

        private static string StripQuotes(string val, out bool wasQuoted)
        {
            if (val != null && val.Length >= 2 && val[0] == '"' && val[val.Length - 1] == '"')
            {
                wasQuoted = true;
                return val.Substring(1, val.Length - 2);
            }
            wasQuoted = false;
            return val ?? "";
        }

        private static string SplitTiming(string text, out string timing)
        {
            var m = TimingPrefixRx.Match(text ?? "");
            if (m.Success)
            {
                timing = m.Groups[1].Value;
                return m.Groups[2].Value;
            }
            timing = "";
            return text ?? "";
        }

        private static Dictionary<string, Dictionary<string, string>> LoadOverrideJson(string jsonPath)
        {
            var map = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            if (!File.Exists(jsonPath)) return map;

            string raw = File.ReadAllText(jsonPath, Utf8NoBom);
            if (string.IsNullOrWhiteSpace(raw)) return map;

            var ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            var rootObj = ser.Deserialize<Dictionary<string, object>>(raw);
            if (rootObj == null) return map;

            foreach (var secKv in rootObj)
            {
                var sub = secKv.Value as Dictionary<string, object>;
                if (sub == null) continue;
                var secDict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var kv in sub)
                {
                    secDict[kv.Key] = kv.Value != null ? kv.Value.ToString() : "";
                }
                map[secKv.Key] = secDict;
            }
            return map;
        }

        private static bool TryGetMapVal(Dictionary<string, Dictionary<string, string>> map, string sec, string key, out string val)
        {
            val = null;
            if (map == null) return false;
            Dictionary<string, string> d;
            if (map.TryGetValue(sec, out d) && d.TryGetValue(key, out val)) return true;
            return false;
        }

        public static List<TranslationEntry> LoadAllEntries(string root, HashSet<char> fontGlyphs)
        {
            var list = new List<TranslationEntry>(52000);
            string batchDir = Path.Combine(root, @"Workspace\Translation\Batches");

            foreach (string locFile in LocalizationFiles)
            {
                string engPath = Path.Combine(root, @"Workspace\Localization\eng\" + locFile + ".eng");
                string korPath = Path.Combine(root, @"Workspace\Localization\kor\" + locFile + ".kor");
                string baseJson = Path.Combine(batchDir, "01_" + locFile + ".json");
                string userJson = Path.Combine(batchDir, "99_User_Overrides_" + locFile + ".json");

                var baseMap = LoadOverrideJson(baseJson);
                var userMap = LoadOverrideJson(userJson);

                LoadIniPair(list, locFile, engPath, korPath, baseMap, userMap, fontGlyphs);
            }

            return list;
        }

        private static Dictionary<string, Dictionary<string, string>> ParseEditableIniSections(string path)
        {
            var result = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            if (!File.Exists(path)) return result;
            string curSec = "";
            foreach (string line in File.ReadAllLines(path, Utf8NoBom))
            {
                string t = line.Trim();
                if (t.StartsWith("[") && t.EndsWith("]"))
                {
                    curSec = t.Substring(1, t.Length - 2);
                    if (!result.ContainsKey(curSec))
                        result[curSec] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    continue;
                }
                if (string.IsNullOrEmpty(t) || t.StartsWith(";")) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line.Substring(0, eq).Trim();
                string val = line.Substring(eq + 1);
                bool dq;
                string unq = StripQuotes(val, out dq);
                if (PureButtonSeqRx.IsMatch(unq)) continue;
                if (!result.ContainsKey(curSec))
                    result[curSec] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                if (!result[curSec].ContainsKey(key))
                    result[curSec][key] = val;
            }
            return result;
        }

        private static void LoadIniPair(
            List<TranslationEntry> list,
            string sourceFile,
            string engPath,
            string korPath,
            Dictionary<string, Dictionary<string, string>> baseBatchMap,
            Dictionary<string, Dictionary<string, string>> userOverrideMap,
            HashSet<char> fontGlyphs)
        {
            if (!File.Exists(engPath)) return;

            var korMap = ParseEditableIniSections(korPath);
            string[] lines = File.ReadAllLines(engPath, Utf8NoBom);
            string curSec = "";
            var seenInSec = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (string line in lines)
            {
                string t = line.Trim();
                if (t.StartsWith("[") && t.EndsWith("]"))
                {
                    curSec = t.Substring(1, t.Length - 2);
                    seenInSec.Clear();
                    continue;
                }
                if (string.IsNullOrEmpty(t) || t.StartsWith(";")) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;

                string key = line.Substring(0, eq).Trim();
                string rawEng = line.Substring(eq + 1);

                // Skip internal engine language header [Agora] Language=eng
                if (curSec.Equals("Agora", StringComparison.OrdinalIgnoreCase) &&
                    key.Equals("Language", StringComparison.OrdinalIgnoreCase))
                    continue;

                bool engQuoted;
                string engUnq = StripQuotes(rawEng, out engQuoted);

                // Skip pure button input sequences so users don't accidentally break controls
                if (PureButtonSeqRx.IsMatch(engUnq)) continue;

                // Skip duplicate keys within the same section (keep first editable occurrence)
                if (!seenInSec.Add(key)) continue;

                string timing;
                string engBody = SplitTiming(engUnq, out timing);

                // Current Korean from compiled .kor file
                string rawKor;
                if (!TryGetMapVal(korMap, curSec, key, out rawKor)) rawKor = rawEng;
                bool dummyQ;
                string korUnq = StripQuotes(rawKor, out dummyQ);
                string dummyT;
                string korBody = string.IsNullOrEmpty(timing) ? korUnq : SplitTiming(korUnq, out dummyT);

                // User override?
                string userVal;
                bool hasUserOv = TryGetMapVal(userOverrideMap, curSec, key, out userVal);

                string baseBody = korBody;
                if (hasUserOv)
                {
                    string rawBaseOv;
                    if (TryGetMapVal(baseBatchMap, curSec, key, out rawBaseOv))
                    {
                        string bUnq = StripQuotes(rawBaseOv, out dummyQ);
                        baseBody = string.IsNullOrEmpty(timing) ? bUnq : SplitTiming(bUnq, out dummyT);
                    }
                    else
                    {
                        baseBody = engBody;
                    }
                    string uUnq = StripQuotes(userVal, out dummyQ);
                    korBody = string.IsNullOrEmpty(timing) ? uUnq : SplitTiming(uUnq, out dummyT);
                }

                var entry = new TranslationEntry
                {
                    Index = list.Count,
                    SourceFile = sourceFile,
                    Category = ClassifyCategory(sourceFile, curSec),
                    Section = curSec,
                    Key = key,
                    TimingPrefix = timing,
                    WasQuoted = engQuoted,
                    English = engBody,
                    BaseKorean = baseBody,
                    SavedKorean = korBody,
                    CurrentKorean = korBody,
                    HasSavedUserOverride = hasUserOv
                };

                ValidateEntry(entry, fontGlyphs);
                list.Add(entry);
            }
        }

        public static void ValidateEntry(TranslationEntry entry, HashSet<char> fontGlyphs)
        {
            var errors = new List<string>();
            var warns = new List<string>();

            string text = entry.CurrentKorean ?? "";

            // 1. Check encoding corruption & unsupported font glyphs
            if (text.IndexOf('\uFFFD') >= 0)
            {
                errors.Add("인코딩 손상 문자(U+FFFD) 포함");
            }

            if (fontGlyphs != null && fontGlyphs.Count > 0)
            {
                var missing = new List<char>();
                var missingSet = new HashSet<char>();
                for (int i = 0; i < text.Length; i++)
                {
                    char c = text[i];
                    if (c == '\\' && i + 1 < text.Length && (text[i + 1] == 'n' || text[i + 1] == 't' || text[i + 1] == '"'))
                    {
                        i++;
                        continue;
                    }
                    if (c == '\r' || c == '\n' || c == '\t' || c == ' ') continue;
                    if (!fontGlyphs.Contains(c) && missingSet.Add(c))
                    {
                        missing.Add(c);
                    }
                }
                if (missing.Count > 0)
                {
                    var sb = new StringBuilder("폰트 미지원 문자: ");
                    for (int i = 0; i < Math.Min(missing.Count, 8); i++)
                    {
                        if (i > 0) sb.Append(", ");
                        sb.AppendFormat("'{0}'(U+{1:X4})", missing[i], (int)missing[i]);
                    }
                    if (missing.Count > 8) sb.AppendFormat(" 외 {0}자", missing.Count - 8);
                    errors.Add(sb.ToString());
                }
            }

            // 2. Check printf placeholders match English
            var engFmt = ExtractSortedMatches(PrintfRx, entry.English);
            var korFmt = ExtractSortedMatches(PrintfRx, text);
            if (!engFmt.SequenceEqual(korFmt))
            {
                warns.Add(string.Format("서식 지정자 불일치 (원문: {0} / 번역: {1})",
                    engFmt.Count == 0 ? "없음" : string.Join(", ", engFmt),
                    korFmt.Count == 0 ? "없음" : string.Join(", ", korFmt)));
            }

            // 3. Check [button/UI] tags match English
            var engTags = ExtractSortedMatches(BracketTagRx, entry.English);
            var korTags = ExtractSortedMatches(BracketTagRx, text);
            if (!engTags.SequenceEqual(korTags))
            {
                warns.Add(string.Format("버튼/UI 태그 불일치 (원문: {0} / 번역: {1})",
                    engTags.Count == 0 ? "없음" : string.Join(" ", engTags),
                    korTags.Count == 0 ? "없음" : string.Join(" ", korTags)));
            }

            if (errors.Count > 0)
            {
                entry.ValidationSeverity = "ERROR";
                entry.ValidationMessage = string.Join(" | ", errors.Concat(warns));
            }
            else if (warns.Count > 0)
            {
                entry.ValidationSeverity = "WARN";
                entry.ValidationMessage = string.Join(" | ", warns);
            }
            else
            {
                entry.ValidationSeverity = "";
                entry.ValidationMessage = "";
            }
        }

        private static List<string> ExtractSortedMatches(Regex rx, string s)
        {
            var res = new List<string>();
            if (string.IsNullOrEmpty(s)) return res;
            foreach (Match m in rx.Matches(s)) res.Add(m.Value);
            res.Sort(StringComparer.Ordinal);
            return res;
        }

        /// <summary>
        /// Saves all entries modified from BaseKorean into
        /// Workspace\Translation\Batches\99_User_Overrides_<SourceFile>.json.
        /// Keeps all 01_<SourceFile>.json baseline batches completely untouched.
        /// </summary>
        public static int SaveUserOverrides(string root, List<TranslationEntry> entries)
        {
            var byFile = new Dictionary<string, SortedDictionary<string, SortedDictionary<string, string>>>(StringComparer.OrdinalIgnoreCase);
            foreach (string lf in LocalizationFiles)
                byFile[lf] = new SortedDictionary<string, SortedDictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

            int totalSavedOverrides = 0;

            foreach (var e in entries)
            {
                if (e.IsModifiedFromBase)
                {
                    string valToStore = string.IsNullOrEmpty(e.TimingPrefix)
                        ? e.CurrentKorean
                        : (e.TimingPrefix + e.CurrentKorean);

                    SortedDictionary<string, SortedDictionary<string, string>> fileDict;
                    if (!byFile.TryGetValue(e.SourceFile, out fileDict))
                    {
                        fileDict = new SortedDictionary<string, SortedDictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
                        byFile[e.SourceFile] = fileDict;
                    }
                    AddNested(fileDict, e.Section, e.Key, valToStore);
                    e.HasSavedUserOverride = true;
                    totalSavedOverrides++;
                }
                else
                {
                    e.HasSavedUserOverride = false;
                }
                e.SavedKorean = e.CurrentKorean;
            }

            string batchDir = Path.Combine(root, @"Workspace\Translation\Batches");
            foreach (var kv in byFile)
            {
                string outPath = Path.Combine(batchDir, "99_User_Overrides_" + kv.Key + ".json");
                if (kv.Value.Count > 0)
                {
                    WritePrettyUtf8Json(outPath, kv.Value);
                }
                else if (File.Exists(outPath))
                {
                    File.Delete(outPath);
                }
            }

            return totalSavedOverrides;
        }

        private static void AddNested(
            SortedDictionary<string, SortedDictionary<string, string>> dict,
            string sec, string key, string val)
        {
            SortedDictionary<string, string> sub;
            if (!dict.TryGetValue(sec, out sub))
            {
                sub = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                dict[sec] = sub;
            }
            sub[key] = val;
        }

        private static string EscapeJsonString(string s)
        {
            var sb = new StringBuilder(s.Length + 8);
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 32) sb.AppendFormat("\\u{0:X4}", (int)c);
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
            return sb.ToString();
        }

        public static void WritePrettyUtf8Json(string path, SortedDictionary<string, SortedDictionary<string, string>> data)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            var sb = new StringBuilder();
            sb.AppendLine("{");
            int sIdx = 0;
            foreach (var sec in data)
            {
                sIdx++;
                sb.Append("  ").Append(EscapeJsonString(sec.Key)).AppendLine(": {");
                int kIdx = 0;
                foreach (var kv in sec.Value)
                {
                    kIdx++;
                    sb.Append("    ")
                      .Append(EscapeJsonString(kv.Key))
                      .Append(": ")
                      .Append(EscapeJsonString(kv.Value))
                      .AppendLine(kIdx < sec.Value.Count ? "," : "");
                }
                sb.Append("  }").AppendLine(sIdx < data.Count ? "," : "");
            }
            sb.AppendLine("}");
            File.WriteAllText(path, sb.ToString(), Utf8NoBom);
        }

        public static void ExportCsv(string path, IEnumerable<TranslationEntry> rows)
        {
            var sb = new StringBuilder();
            sb.AppendLine("파일,카테고리,섹션,키,자막타이밍,영문원문,현재번역,상태");
            foreach (var e in rows)
            {
                string status = e.ValidationSeverity != "" ? e.ValidationSeverity
                    : (e.IsModifiedFromBase ? "사용자수정" : "정상");
                sb.Append(CsvCell(e.SourceFile)).Append(',')
                  .Append(CsvCell(e.Category)).Append(',')
                  .Append(CsvCell(e.Section)).Append(',')
                  .Append(CsvCell(e.Key)).Append(',')
                  .Append(CsvCell(e.TimingPrefix)).Append(',')
                  .Append(CsvCell(e.English)).Append(',')
                  .Append(CsvCell(e.CurrentKorean)).Append(',')
                  .AppendLine(CsvCell(status));
            }
            File.WriteAllText(path, sb.ToString(), Utf8Bom);
        }

        private static string CsvCell(string s)
        {
            if (string.IsNullOrEmpty(s)) return "\"\"";
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        }

        public static int RunPowerShellScript(string scriptPath, string extraArgs, Action<string> onOutput)
        {
            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = string.Format("-NoProfile -ExecutionPolicy Bypass -File \"{0}\" {1}", scriptPath, extraArgs ?? ""),
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            using (var proc = new Process { StartInfo = psi })
            {
                proc.OutputDataReceived += (s, e) => { if (e.Data != null && onOutput != null) onOutput(e.Data); };
                proc.ErrorDataReceived += (s, e) => { if (e.Data != null && onOutput != null) onOutput("[ERR] " + e.Data); };
                proc.Start();
                proc.BeginOutputReadLine();
                proc.BeginErrorReadLine();
                proc.WaitForExit();
                return proc.ExitCode;
            }
        }
    }
}
