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
        static TestSaveSandbox() { EditorApplication.playModeStateChanged += OnPlayModeChanged; }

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
            Debug.Log("[StockGame] 저장 샌드박스 사용 중: " + SandboxDir);
        }

        static void OnPlayModeChanged(PlayModeStateChange s)
        {
            if (s == PlayModeStateChange.EnteredEditMode && Active)
            {
                Game.SaveDirOverride = null;
                Debug.Log("[StockGame] 저장 샌드박스 해제 (실제 저장 경로로 복귀)");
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
