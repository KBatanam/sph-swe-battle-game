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
        private const string VerificationApplicationName =
            "sph-swe-battle-game-verify.app";

        [MenuItem("Tools/Battle/Build/Build macOS Player")]
        public static void BuildMacOSPlayer()
        {
            var outputPath = Path.Combine(OutputDirectory, ApplicationName);
            BuildMacOSPlayer(outputPath, BuildOptions.None);
        }

        /// <summary>
        /// M4の自動検証用に、開発ビルドのmacOSプレイヤーを出力する。
        /// 開発ビルドにだけ検証用の自動試合ドライバが含まれる。
        /// </summary>
        [MenuItem("Tools/Battle/Build/Build macOS Verification Player")]
        public static void BuildMacOSVerificationPlayer()
        {
            var outputPath = Path.Combine(OutputDirectory, VerificationApplicationName);
            BuildMacOSPlayer(outputPath, BuildOptions.Development);
        }

        public static void BuildMacOSPlayer(string outputPath, BuildOptions buildOptions)
        {
            var options = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = outputPath,
                target = BuildTarget.StandaloneOSX,
                options = buildOptions,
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
