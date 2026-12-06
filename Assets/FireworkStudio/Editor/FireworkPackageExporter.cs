using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace FireworkStudio.EditorTools
{
    public static class FireworkPackageExporter
    {
        const string Studio = "Assets/FireworkStudio";
        const string Prefabs = Studio + "/Prefabs";
        const string DemoScene = "Assets/VR_23101685 1/vr_23101685.unity";

        [MenuItem("Tools/Firework Studio/Export Demo and Prefabs")]
        public static void Export()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || PrefabStageUtility.GetCurrentPrefabStage() != null)
                throw new InvalidOperationException("Exit Play Mode or Prefab Mode before exporting.");

            string output = EditorUtility.SaveFilePanel("Export Firework Studio", "", "FireworkStudio-Preview", "unitypackage");
            if (!string.IsNullOrEmpty(output)) Build(output);
        }

        public static void Build(string output)
        {
            var previous = SceneManager.GetActiveScene();
            var scene = SceneManager.GetSceneByPath(DemoScene);
            bool openedHere = !scene.isLoaded;
            if (openedHere) scene = EditorSceneManager.OpenScene(DemoScene, OpenSceneMode.Additive);
            try
            {
                if (scene.isDirty)
                    throw new InvalidOperationException("Save the demo scene before exporting so the package matches the prefabs.");
                if (!AssetDatabase.IsValidFolder(Prefabs)) AssetDatabase.CreateFolder(Studio, "Prefabs");

                var roots = scene.GetRootGameObjects();
                var collection = roots.Single(root => root.GetComponent<FireworkTrioMarker>() != null);
                var props = collection.GetComponentsInChildren<FireworkProp>(true);
                if (props.Length != 4) throw new InvalidOperationException("Expected three rockets and one sparkler in the demo.");
                foreach (var prop in props)
                {
                    var grab = prop.GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>();
                    if (grab == null || prop.GetComponent<Rigidbody>() == null ||
                        (prop.kind == FireworkPropKind.Rocket && (prop.ignitionPoint == null || prop.tailPoint == null)) ||
                        (prop.kind == FireworkPropKind.Sparkler && prop.tipPoint == null))
                        throw new InvalidOperationException("Incomplete firework setup: " + prop.name);
                    SavePrefab(prop.gameObject, prop.kind == FireworkPropKind.Sparkler ? "Sparkler" : prop.showMode.ToString());
                }
                SavePrefab(collection, "Firework Collection");
                var settings = roots.Single(root => root.GetComponent<Secondary.AfterburstSettings>() != null);
                SavePrefab(settings, "Afterburst Settings");
                AssetDatabase.SaveAssets();

                var paths = AssetDatabase.GetAllAssetPaths().Where(path =>
                    path.StartsWith(Studio + "/Runtime/", StringComparison.Ordinal) ||
                    path.StartsWith(Studio + "/Resources/", StringComparison.Ordinal) ||
                    path.StartsWith(Studio + "/Shaders/", StringComparison.Ordinal) ||
                    path.StartsWith(Studio + "/Samples/Image Outline/", StringComparison.Ordinal) ||
                    path.StartsWith(Prefabs + "/", StringComparison.Ordinal));
                var inputs = paths.Where(path => !AssetDatabase.IsValidFolder(path))
                    .Concat(new[] { DemoScene, Studio + "/Package Guide.txt", Studio + "/Editor/FireworkImageOutlineEditor.cs",
                        Studio + "/Editor/FireworkPropInspector.cs", Studio + "/Editor/ImageFireworkCreator.cs",
                        Studio + "/Models/Rocket/Image Outline Accent.mat" }).ToArray();
                var exportPaths = AssetDatabase.GetDependencies(inputs, true)
                    .Where(path => path.StartsWith("Assets/", StringComparison.Ordinal) && !AssetDatabase.IsValidFolder(path))
                    .ToArray();
                if (exportPaths.Any(path => path.StartsWith("Assets/UnityAutomationBackups/", StringComparison.Ordinal)))
                    throw new InvalidOperationException("A demo asset still depends on a local automation backup.");

                AssetDatabase.ExportPackage(exportPaths, output, ExportPackageOptions.Default);
                if (!File.Exists(output)) throw new IOException("Unity did not create the package.");
                Debug.Log($"Firework Studio exported {exportPaths.Length} assets to {output}");
            }
            finally
            {
                if (openedHere) EditorSceneManager.CloseScene(scene, true);
                if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
            }
        }

        static void SavePrefab(GameObject source, string name)
        {
            string path = Prefabs + "/" + name + ".prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(source, path, out bool success);
            if (!success || prefab == null || prefab.GetComponentsInChildren<FireworkProp>(true)
                    .Any(prop => prop.kind == FireworkPropKind.Rocket
                        ? prop.ignitionPoint == null || prop.tailPoint == null : prop.tipPoint == null))
                throw new InvalidOperationException("Could not save prefab with its required references: " + path);
        }
    }
}
