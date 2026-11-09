using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace SphSwe.Editor
{
    /// <summary>
    /// ネットワーク対戦の動作確認用にmacOSスタンドアロンプレイヤーをビルドする。
    /// Build Settingsのシーン一覧に依存せず、常にゲームシーンを明示指定する。
    /// </summary>
    public static class BattleBuildMenu
    {
        private const string ScenePath = "Assets/SphSwe/Scenes/sph_swe.unity";
        private const string OutputDirectory = "Builds/macOS";
        private const string ApplicationName = "sph-swe-battle-game.app";

        [MenuItem("Tools/Battle/Build/Build macOS Player")]
        public static void BuildMacOSPlayer()
        {
            var outputPath = Path.Combine(OutputDirectory, ApplicationName);
            BuildMacOSPlayer(outputPath);
        }

        public static void BuildMacOSPlayer(string outputPath)
        {
            var options = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = outputPath,
                target = BuildTarget.StandaloneOSX,
                options = BuildOptions.None,
            };

            var report = BuildPipeline.BuildPlayer(options);

            if (report.summary.result == BuildResult.Succeeded)
            {
                Debug.Log($"Battle build succeeded: {outputPath}");
                return;
            }

            Debug.LogError($"Battle build failed: {report.summary.result} ({report.summary.totalErrors} errors)");
        }
    }
}
