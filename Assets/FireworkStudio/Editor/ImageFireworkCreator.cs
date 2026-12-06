using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FireworkStudio.EditorTools
{
    internal sealed class ImageFireworkCreator : EditorWindow
    {
        const string AddMenu = "Assets/Firework Studio/Add Image Firework to Scene";
        const string UndoLabel = "Add Image Firework";
        const string RackName = "Firework Studio - Image Fireworks";
        const string TemplatePath = "Assets/FireworkStudio/Prefabs/Combined.prefab";
        const string AccentPath = "Assets/FireworkStudio/Models/Rocket/Image Outline Accent.mat";
        const float Spacing = .60f;
        static readonly int GripGlow = Shader.PropertyToID("_GripGlow");

        string error;

        [MenuItem("Tools/Firework Studio/Add Image Firework")]
        static void Open() => GetWindow<ImageFireworkCreator>("Add Image Firework");

        [MenuItem(AddMenu, true)]
        static bool CanAdd() => Selection.activeObject is Texture2D png &&
            AssetDatabase.GetAssetPath(png).EndsWith(".png", StringComparison.OrdinalIgnoreCase);

        [MenuItem(AddMenu)]
        static void AddSelected()
        {
            try { AddToScene((Texture2D)Selection.activeObject); }
            catch (Exception exception) when (exception is InvalidOperationException or IOException)
            { EditorUtility.DisplayDialog("Add Image Firework", exception.Message, "OK"); }
        }

        void OnGUI()
        {
            EditorGUILayout.HelpBox("Drop a PNG from Project to create and place a lime image rocket in the current scene.",
                MessageType.Info);
            var png = (Texture2D)EditorGUILayout.ObjectField("PNG Image", null, typeof(Texture2D), false);
            if (png != null)
            {
                try { AddToScene(png); error = null; }
                catch (Exception exception) when (exception is InvalidOperationException or IOException)
                { error = exception.Message; }
            }
            if (!string.IsNullOrEmpty(error)) EditorGUILayout.HelpBox(error, MessageType.Warning);
        }

        internal static FireworkProp AddToScene(Texture2D png)
        {
            var scene = SceneManager.GetActiveScene();
            if (EditorApplication.isPlayingOrWillChangePlaymode || PrefabStageUtility.GetCurrentPrefabStage() != null ||
                !scene.IsValid() || !scene.isLoaded)
                throw new InvalidOperationException("Open the target scene in Edit Mode before adding an image firework.");

            var template = AssetDatabase.LoadAssetAtPath<GameObject>(TemplatePath);
            var accent = AssetDatabase.LoadAssetAtPath<Material>(AccentPath);
            if (template == null || !template.TryGetComponent<FireworkProp>(out _) || accent == null)
                throw new InvalidOperationException("The Combined firework prefab or the image rocket material is missing.");

            var pattern = FireworkImageOutlineEditor.GetOrCreate(png);
            Undo.IncrementCurrentGroup();
            int undo = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(UndoLabel);
            try
            {
                Transform rack = FindOrCreateRack(scene);
                Vector3 position = FindFreeSlot(rack);
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(template, scene);
                Undo.RegisterCreatedObjectUndo(instance, UndoLabel);
                Undo.SetTransformParent(instance.transform, rack, UndoLabel);
                Undo.RecordObjects(new UnityEngine.Object[] { instance, instance.transform }, UndoLabel);
                instance.name = GameObjectUtility.GetUniqueNameForSibling(rack, "Image Firework - " + png.name);
                instance.transform.SetLocalPositionAndRotation(position, Quaternion.identity);

                var prop = instance.GetComponent<FireworkProp>();
                Undo.RecordObject(prop, UndoLabel);
                prop.imageOutline = pattern;
                foreach (var renderer in instance.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (renderer.sharedMaterial == null || !renderer.sharedMaterial.HasProperty(GripGlow)) continue;
                    Undo.RecordObject(renderer, UndoLabel);
                    renderer.sharedMaterial = accent;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
                }
                PrefabUtility.RecordPrefabInstancePropertyModifications(prop);
                PrefabUtility.RecordPrefabInstancePropertyModifications(instance);
                PrefabUtility.RecordPrefabInstancePropertyModifications(instance.transform);
                EditorSceneManager.MarkSceneDirty(scene);
                Undo.CollapseUndoOperations(undo);
                Selection.activeGameObject = instance;
                return prop;
            }
            catch
            {
                Undo.RevertAllDownToGroup(undo);
                throw;
            }
        }

        static Transform FindOrCreateRack(Scene scene)
        {
            foreach (var root in scene.GetRootGameObjects())
                if (root.name == RackName) return root.transform;

            var rack = new GameObject(RackName);
            Undo.RegisterCreatedObjectUndo(rack, UndoLabel);
            Undo.RecordObject(rack.transform, UndoLabel);
            foreach (var root in scene.GetRootGameObjects())
            {
                var trio = root.GetComponentInChildren<FireworkTrioMarker>();
                if (trio == null) continue;
                Transform stand = trio.transform;
                float rightmost = 0f;
                foreach (var prop in stand.GetComponentsInChildren<FireworkProp>(true))
                    rightmost = Mathf.Max(rightmost, stand.InverseTransformPoint(prop.transform.position).x);
                rack.transform.SetPositionAndRotation(
                    stand.TransformPoint(new Vector3(rightmost + Spacing, 0f, 0f)), stand.rotation);
                return rack.transform;
            }

            Camera camera = Camera.main;
            if (camera != null && camera.gameObject.scene == scene)
            {
                Vector3 forward = Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up).normalized;
                if (forward == Vector3.zero) forward = Vector3.forward;
                rack.transform.SetPositionAndRotation(camera.transform.position + forward * 1.5f - Vector3.up * .2f,
                    Quaternion.LookRotation(forward, Vector3.up));
            }
            else rack.transform.position = new Vector3(0f, 1.15f, 1.5f);
            return rack.transform;
        }

        static Vector3 FindFreeSlot(Transform rack)
        {
            var props = rack.GetComponentsInChildren<FireworkProp>(true);
            for (int i = 0; ; i++)
            {
                var candidate = new Vector3((i % 3) * Spacing, 0f, (i / 3) * Spacing);
                bool occupied = false;
                foreach (var prop in props)
                {
                    Vector3 previous = rack.InverseTransformPoint(prop.transform.position);
                    if ((previous - candidate).sqrMagnitude >= .25f) continue;
                    occupied = true;
                    break;
                }
                if (!occupied) return candidate;
            }
        }
    }
}
