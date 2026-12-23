// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Injustice2KorEditor
{
    static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        static int Main(string[] args)
        {
            if (args != null && args.Length > 0 && args[0].Equals("--verify", StringComparison.OrdinalIgnoreCase))
            {
                return RunVerify();
            }

            try { SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new EditorForm());
            return 0;
        }

        private static int RunVerify()
        {
            string root = EditorCore.FindProjectRoot();
            if (root == null)
            {
                Console.WriteLine("VERIFY FAIL: Project root not found.");
                return 1;
            }
            string fontName;
            var glyphs = EditorCore.LoadFontGlyphs(root, out fontName);
            var entries = EditorCore.LoadAllEntries(root, glyphs);

            int storyCount = entries.Count(e => e.Category == "스토리 / 시네마틱 자막");
            int endingCount = entries.Count(e => e.Category == "캐릭터 엔딩 (멀티버스)");
            int errCount = entries.Count(e => e.ValidationSeverity == "ERROR");
            int warnCount = entries.Count(e => e.ValidationSeverity == "WARN");
            int timedCount = entries.Count(e => !string.IsNullOrEmpty(e.TimingPrefix));

            Console.WriteLine("Loaded {0:N0} editable entries (Story={1:N0}, Endings={2:N0}, TimedSubtitles={3:N0}) | Font={4} ({5:N0} glyphs)",
                entries.Count, storyCount, endingCount, timedCount, fontName, glyphs.Count);
            Console.WriteLine("Live QA check: {0} ERROR(s), {1} WARN(s)", errCount, warnCount);

            if (errCount > 0)
            {
                foreach (var bad in entries.Where(e => e.ValidationSeverity == "ERROR").Take(15))
                    Console.WriteLine("  [{0}] {1}/{2}/{3}: {4}", bad.ValidationSeverity, bad.SourceFile, bad.Section, bad.Key, bad.ValidationMessage);
                return 2;
            }

            if (warnCount > 0)
            {
                foreach (var bad in entries.Where(e => e.ValidationSeverity == "WARN").Take(15))
                    Console.WriteLine("  [{0}] {1}/{2}/{3}: {4}", bad.ValidationSeverity, bad.SourceFile, bad.Section, bad.Key, bad.ValidationMessage);
            }

            // Synthetic validator sanity test
            var testEntry = new TranslationEntry
            {
                English = "Press [R2] to deal %d damage.",
                CurrentKorean = "똠방각하 [R1] 테스트"
            };
            EditorCore.ValidateEntry(testEntry, glyphs);
            if (testEntry.ValidationSeverity != "ERROR" ||
                !testEntry.ValidationMessage.Contains("폰트 미지원") ||
                !testEntry.ValidationMessage.Contains("서식 지정자") ||
                !testEntry.ValidationMessage.Contains("버튼/UI 태그"))
            {
                Console.WriteLine("VERIFY FAIL: Synthetic QA detector failed: " + testEntry.ValidationMessage);
                return 3;
            }

            Console.WriteLine("Synthetic QA check PASSED: " + testEntry.ValidationMessage);
            Console.WriteLine("EDITOR VERIFY OK!");
            return 0;
        }
    }
}
