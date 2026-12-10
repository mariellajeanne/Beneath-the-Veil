using System.IO;
using System.Linq;
using System.Security.Cryptography;
using BeneathTheVeil.EditorTools;
using BeneathTheVeil.EditorTools.Builder;
using BeneathTheVeil.Environment;
using BeneathTheVeil.Interactions;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BeneathTheVeil.Tests
{
    /// <summary>
    /// Edit Mode checks: the saved scene is made of editable prefab instances, nothing behind a veil
    /// leaks in the saved state, and the safe builder never rewrites existing assets.
    /// </summary>
    public class TowerEditModeTests
    {
        [OneTimeSetUp]
        public void OpenScene()
        {
            EditorSceneManager.OpenScene(BuildPaths.MainScene, OpenSceneMode.Single);
        }

        private static Tower Tower => Object.FindFirstObjectByType<Tower>();

        [Test]
        public void EveryFloor_IsASavedPrefabInstance()
        {
            Assert.That(Tower.Floors.Count, Is.EqualTo(20));
            foreach (TowerFloor floor in Tower.Floors)
            {
                Assert.IsTrue(PrefabUtility.IsPartOfPrefabInstance(floor.gameObject), floor.name);
                Assert.AreEqual($"Floor_{floor.FloorNumber:00}", floor.name);
            }

            Assert.IsTrue(PrefabUtility.IsPartOfPrefabInstance(Tower.FinalChamber.gameObject));
        }

        [Test]
        public void UnrevealedWisdomAreas_LookIdentical_AndHideTheirContents()
        {
            Material veil = null;
            foreach (TowerFloor floor in Tower.Floors)
            {
                WisdomArea area = floor.WisdomArea;
                var renderer = area.transform.Find("Veil").GetComponent<MeshRenderer>();
                veil ??= renderer.sharedMaterial;
                Assert.AreSame(veil, renderer.sharedMaterial, $"{floor.name}: every veil shares one material");
                Assert.IsFalse(area.transform.Find("Contents").gameObject.activeSelf, $"{floor.name}: contents start hidden");
                Assert.AreEqual(UnityEngine.Rendering.ShadowCastingMode.Off, renderer.shadowCastingMode, $"{floor.name}: veil casts no shadow");
            }
        }

        [Test]
        public void ClosedChests_DoNotLeakGems()
        {
            foreach (TowerFloor floor in Tower.Floors)
            {
                Gemstone gem = floor.Chest.Contents;
                Assert.AreEqual(floor.HasSanctuary, gem != null, $"{floor.name}: gem only on gem floors");
                if (gem == null) continue;
                Assert.IsFalse(gem.GetComponentInChildren<Light>(true).enabled, $"{floor.name}: gem light off while hidden");
                Assert.IsFalse(gem.GetComponentInChildren<ParticleSystem>(true).main.playOnAwake, $"{floor.name}: gem sparkles off while hidden");
            }
        }

        [Test]
        public void UnusedElixirs_AreIdentical()
        {
            Material liquid = null;
            foreach (TowerFloor floor in Tower.Floors)
            {
                var renderer = floor.ElixirStand.transform.Find("Bottle/Liquid").GetComponent<MeshRenderer>();
                liquid ??= renderer.sharedMaterial;
                Assert.AreSame(liquid, renderer.sharedMaterial, floor.name);
                Assert.IsFalse(PrefabUtility.GetObjectOverrides(floor.ElixirStand.gameObject).Any(o => o.instanceObject is MeshRenderer),
                    $"{floor.name}: elixir has no per-floor visual overrides");
            }
        }

        [Test]
        public void DebugTools_AreSeparate_AndSwitchOffInReleaseBuilds()
        {
            var debugRoot = GameObject.Find("DebugTools");
            Assert.IsNotNull(debugRoot, "Debug tools live on their own removable GameObject");
            Assert.IsNotNull(debugRoot.GetComponent<BeneathTheVeil.DebugTools.DebugToolsGate>(), "Release-build gate present");
            var guard = new SerializedObject(debugRoot.GetComponent<BeneathTheVeil.DebugTools.DebugToolsGate>());
            Assert.IsFalse(guard.FindProperty("enabledInReleaseBuilds").boolValue,
                "Development navigation must remain disabled in the normal release");
            Assert.That(Object.FindObjectsByType<BeneathTheVeil.DebugTools.DebugTravel>(FindObjectsSortMode.None).All(t => t.gameObject == debugRoot),
                "No debug components outside the DebugTools object");
        }

        [Test]
        public void Floor21_IsNeverAThrowTarget_AndStartsDormant()
        {
            Assert.IsNull(Tower.FinalChamber.GetComponentInChildren<WisdomArea>(true), "Floor 21 has no Wisdom Area");
            foreach (Monument monument in Tower.FinalChamber.Monuments)
            {
                Assert.That(monument.GetComponentInChildren<Light>(true).intensity, Is.EqualTo(0f), $"{monument.name} dormant");
            }
        }

        [Test]
        public void SafeBuild_DoesNotRewriteExistingAssets()
        {
            string[] files = Directory.GetFiles("Assets/Game", "*.*", SearchOption.AllDirectories)
                .Where(f => !f.EndsWith(".meta") && (f.Contains("Prefabs") || f.Contains("Art") || f.Contains("Animation") || f.Contains("Data")))
                .ToArray();
            string Hash(string path)
            {
                using var md5 = MD5.Create();
                return System.BitConverter.ToString(md5.ComputeHash(File.ReadAllBytes(path)));
            }

            var before = files.ToDictionary(f => f, Hash);
            TowerBuildPipeline.BuildAssets(new BuildContext(false));
            AssetDatabase.SaveAssets();
            string[] changed = files.Where(f => Hash(f) != before[f]).ToArray();
            Assert.That(changed, Is.Empty, "Build Missing must not modify existing assets: " + string.Join(", ", changed));
        }

        [Test]
        public void Project_Validates()
        {
            Assert.That(ProjectValidator.ValidateAll(), Is.Zero);
        }
    }
}
