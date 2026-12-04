using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace StockGame.EditorTools
{
    /// <summary>
    /// 점검 보고서 파일 규칙 (현재 구현 기준 및 검증 계획): 새 실행 결과는 범위·일자·버전을 파일명과 머리에 남기고
    /// AC ID·증거 ID·GameConfig SHA256·시드/시나리오를 함께 적는다. 과거 버전(v001 등)은 덮어쓰지 않는다.
    /// 파일명: docs/previews/&lt;범위&gt;_&lt;yyyyMMdd&gt;_v&lt;NNN&gt;.md — 버전은 같은 범위의 기존 파일(날짜 없는 v001 포함) 다음 번호.
    /// </summary>
    public static class ReportFiles
    {
        public static string Root { get { return Path.GetFullPath(Path.Combine(Application.dataPath, "..")); } }
        public static string PreviewDir { get { return Path.Combine(Root, "docs/previews"); } }

        /// <summary>확장자 없는 새 보고서 경로와 버전. 같은 범위의 가장 큰 버전 + 1.</summary>
        public static string NextBase(string scope, out int version)
        {
            Directory.CreateDirectory(PreviewDir);
            var re = new Regex("^" + Regex.Escape(scope) + @"_(?:\d{8}_)?v(\d{3})\.");
            int max = 0;
            foreach (var f in Directory.GetFiles(PreviewDir))
            {
                var m = re.Match(Path.GetFileName(f));
                if (m.Success) max = Math.Max(max, int.Parse(m.Groups[1].Value));
            }
            version = max + 1;
            return Path.Combine(PreviewDir, scope + "_" + DateTime.Now.ToString("yyyyMMdd") + "_v" + version.ToString("000"));
        }

        /// <summary>디스크의 GameConfig.asset SHA256 (기준 문서의 「확인한 GameConfig SHA256」과 같은 방식).</summary>
        public static string ConfigSha256()
        {
            string p = Path.Combine(Root, "Assets/Resources/GameConfig.asset");
            return File.Exists(p) ? Game.Sha256(File.ReadAllBytes(p)) : "(GameConfig.asset 없음)";
        }

        /// <summary>보고서 머리. evidence 예: EV-LOGIC-7D-002.</summary>
        public static string Header(string title, string scopeText, int version, string fileBase, string evidence, string acIds, string seedText, string tool)
        {
            var sb = new StringBuilder();
            sb.AppendLine("# " + title + " v" + version.ToString("000"));
            sb.AppendLine();
            sb.AppendLine("- 범위: " + scopeText);
            sb.AppendLine("- 일자·버전: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + " · v" + version.ToString("000") + " · 파일 `" + Path.GetFileName(fileBase) + ".md`");
            sb.AppendLine("- 증거 ID: " + evidence + " · 관련 AC: " + acIds);
            sb.AppendLine("- 설정: GameConfig SHA256 `" + ConfigSha256() + "` · Unity " + Application.unityVersion);
            sb.AppendLine("- 시드·시나리오: " + seedText);
            sb.AppendLine("- 도구: " + tool + " · 이전 버전 파일은 덮어쓰지 않고 그대로 둔다.");
            return sb.ToString();
        }

        public static void Write(string path, string text) { File.WriteAllText(path, text, new UTF8Encoding(false)); }

        public static string Rel(string path) { return path.Replace(Root + Path.DirectorySeparatorChar, "").Replace('\\', '/'); }
    }
}
