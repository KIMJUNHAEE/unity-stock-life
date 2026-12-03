using System.IO;
using UnityEditor;
using UnityEngine;

namespace StockGame.EditorTools
{
    /// <summary>
    /// 에디터 검증용 저장 샌드박스. 실제 저장 폴더(saves)를 복사한 saves_test_sandbox로 저장 경로를 돌리고,
    /// 플레이 모드를 빠져나오면 원래 경로로 되돌린다. 실제 저장 파일은 읽기만 한다.
    /// </summary>
    [InitializeOnLoad]
    public static class TestSaveSandbox
    {
        const string Key = "StockGame.TestSaveSandbox.Dir";

        static TestSaveSandbox()
        {
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            // 플레이 중 도메인 다시 읽기(스크립트 재컴파일 등)로 정적 값이 지워져도 샌드박스를 유지한다
            string dir = SessionState.GetString(Key, "");
            if (!string.IsNullOrEmpty(dir) && EditorApplication.isPlayingOrWillChangePlaymode) Game.SaveDirOverride = dir;
        }

        public static string RealDir { get { return Path.Combine(Application.persistentDataPath, "saves"); } }
        public static string SandboxDir { get { return Path.Combine(Application.persistentDataPath, "saves_test_sandbox"); } }
        public static bool Active { get { return !string.IsNullOrEmpty(Game.SaveDirOverride); } }

        /// <summary>플레이 모드에서 호출. 이미 켜져 있으면 그대로 둔다.</summary>
        public static void Begin()
        {
            if (Active) return;
            if (Directory.Exists(SandboxDir)) Directory.Delete(SandboxDir, true);
            Directory.CreateDirectory(SandboxDir);
            if (Directory.Exists(RealDir))
                foreach (var f in Directory.GetFiles(RealDir))
                    File.Copy(f, Path.Combine(SandboxDir, Path.GetFileName(f)), true);
            Game.SaveDirOverride = SandboxDir;
            SessionState.SetString(Key, SandboxDir);
            Debug.Log("[StockGame] 저장 샌드박스 사용 중: " + SandboxDir);
        }

        static void OnPlayModeChanged(PlayModeStateChange s)
        {
            if (s == PlayModeStateChange.ExitingEditMode) SessionState.EraseString(Key);   // 이전 세션의 남은 값으로 평소 플레이가 샌드박스에 저장되지 않게
            if (s == PlayModeStateChange.EnteredEditMode)
            {
                SessionState.EraseString(Key);
                if (Active)
                {
                    Game.SaveDirOverride = null;
                    Debug.Log("[StockGame] 저장 샌드박스 해제 (실제 저장 경로로 복귀)");
                }
            }
        }

        [MenuItem("StockGame/검증/저장 샌드박스 켜기 (플레이 중)", false, 201)]
        static void BeginMenu()
        {
            if (!Application.isPlaying) { EditorUtility.DisplayDialog("저장 샌드박스", "플레이 모드에서 켜세요.", "확인"); return; }
            Begin();
        }
    }
}
