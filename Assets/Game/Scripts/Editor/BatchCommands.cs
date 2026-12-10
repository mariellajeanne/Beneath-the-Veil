using UnityEditor;
using UnityEngine;

namespace BeneathTheVeil.EditorTools
{
    /// <summary>
    /// Entry points for running the editor tools from the command line, e.g.
    /// Unity.exe -batchmode -projectPath . -executeMethod BeneathTheVeil.EditorTools.BatchCommands.Validate -quit
    /// Each method exits with code 0 on success and 1 on failure so scripts can check the result.
    /// </summary>
    public static class BatchCommands
    {
        public static void Validate()
        {
            Exit(ProjectValidator.ValidateAll() == 0);
        }

        public static void ValidateShaders()
        {
            Exit(ProjectValidator.CheckShaders() == 0);
        }

        /// <summary>Layers, input actions, TextMeshPro essentials (run once before the first build).</summary>
        public static void Setup()
        {
            Builder.TowerBuildPipeline.Setup(new Builder.BuildContext(false));
            Exit(true);
        }

        /// <summary>Creates only what is missing; never overwrites.</summary>
        public static void BuildMissing()
        {
            Builder.TowerBuildMenu.Run(false, false);
            Exit(ProjectValidator.ValidateAll() == 0);
        }

        /// <summary>Development only: regenerates every generated asset and both scenes.</summary>
        public static void RebuildAll()
        {
            Builder.TowerBuildMenu.Run(true, true);
            Exit(ProjectValidator.ValidateAll() == 0);
        }

        /// <summary>Renders the review screenshots to Design/Screenshots (needs a GPU: no -nographics).</summary>
        public static void Capture()
        {
            Exit(ReviewScreenshots.Capture(1280, 720) > 0);
        }

        /// <summary>
        /// Windows 64-bit Development player (debug travel and previews
        /// available) in Builds/Windows. Builds/ is outside Assets and ignored by git.
        /// </summary>
        public static void BuildWindows() => Build("Builds/Windows/BeneathTheVeil.exe", BuildOptions.Development);

        /// <summary>Release player in Builds/WindowsRelease: the debug tools switch themselves off (DebugToolsGate).</summary>
        public static void BuildWindowsRelease() => Build("Builds/WindowsRelease/BeneathTheVeil.exe", BuildOptions.None);

        private static void Build(string exePath, BuildOptions buildOptions)
        {
            Builder.SceneAssembler.RegisterScenes();
            var options = new BuildPlayerOptions
            {
                scenes = System.Array.ConvertAll(EditorBuildSettings.scenes, s => s.path),
                locationPathName = exePath,
                target = BuildTarget.StandaloneWindows64,
                options = buildOptions,
            };

            UnityEditor.Build.Reporting.BuildReport report = BuildPipeline.BuildPlayer(options);
            UnityEditor.Build.Reporting.BuildSummary summary = report.summary;
            Debug.Log($"[Build] Windows player ({buildOptions}): {summary.result}, {summary.totalErrors} error(s), {summary.totalWarnings} warning(s), " +
                      $"{summary.totalSize / (1024f * 1024f):0.0} MB, {summary.totalTime.TotalSeconds:0}s -> {summary.outputPath}");
            Exit(summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded);
        }

        private static void Exit(bool success)
        {
            Debug.Log(success ? "[Batch] SUCCESS" : "[Batch] FAILED");
            if (Application.isBatchMode)
            {
                EditorApplication.Exit(success ? 0 : 1);
            }
        }
    }
}
