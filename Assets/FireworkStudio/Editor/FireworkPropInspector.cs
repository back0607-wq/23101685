using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using FireworkStudio;

namespace FireworkStudio.EditorTools
{
    [CustomEditor(typeof(FireworkProp)), CanEditMultipleObjects]
    public sealed class FireworkPropInspector : UnityEditor.Editor
    {
        bool showOutlineAsset;
        string outlineError;

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            bool allSparklers=true, allRockets=true;
            foreach(var t in targets)
            {
                allSparklers&=((FireworkProp)t).kind==FireworkPropKind.Sparkler;
                allRockets&=((FireworkProp)t).kind==FireworkPropKind.Rocket;
            }
            if(allSparklers)
            {
                EditorGUILayout.HelpBox("SPARKLER: Grip to hold, Trigger to ignite. The coating burns down for the selected duration, then can be relit. No sky projectile or terminal crackle. Smoke, sound and the local light can each be disabled.",MessageType.Info);
                foreach(string key in new[]{"kind","tipPoint","sparklerBurnSeconds","sparklerOptions","hoverAmplitude","hoverSpeed","rotateSpeed"})
                    EditorGUILayout.PropertyField(serializedObject.FindProperty(key),true);
            }
            else
            {
                if(allRockets)
                {
                    var prop=(FireworkProp)target;
                    string message=prop.showMode==FireworkShowMode.CrackleOnly
                        ? "CRACKLE ONLY: independent shaped microbursts. No main streaks or old afterburst."
                        : prop.showMode==FireworkShowMode.TrailsOnly
                        ? "MAIN TRAILS ONLY: existing main burst. No secondary burst or terminal crackle."
                        : "COMBINED: existing main burst + afterburst + terminal crackle. Scene Afterburst Settings still apply.";
                    EditorGUILayout.HelpBox(message,MessageType.Info);
                    DrawPngOutline();
                }
                if(allRockets) DrawPropertiesExcluding(serializedObject,"m_Script","imageOutline","crackleOnly","sparklerOptions","sparklerBurnSeconds");
                else DrawPropertiesExcluding(serializedObject,"m_Script","crackleOnly");
                bool showOptions=false;
                foreach(var t in targets)
                    if(((FireworkProp)t).kind==FireworkPropKind.Rocket&&((FireworkProp)t).showMode==FireworkShowMode.CrackleOnly) showOptions=true;
                if(showOptions) EditorGUILayout.PropertyField(serializedObject.FindProperty("crackleOnly"),true);
            }
            serializedObject.ApplyModifiedProperties();
        }

        void DrawPngOutline()
        {
            var outline = serializedObject.FindProperty("imageOutline");
            bool mixed = outline.hasMultipleDifferentValues;
            var pattern = mixed ? null : outline.objectReferenceValue as FireworkImageOutline;
            Texture2D source = pattern != null ? pattern.SourcePng : null;

            EditorGUILayout.LabelField("Image Firework", EditorStyles.boldLabel);
            EditorGUI.showMixedValue = mixed;
            EditorGUI.BeginChangeCheck();
            var next = (Texture2D)EditorGUILayout.ObjectField(
                new GUIContent("PNG Image", "Drag a PNG from Project to create and assign its outline."),
                source, typeof(Texture2D), false);
            EditorGUI.showMixedValue = false;
            if (EditorGUI.EndChangeCheck())
            {
                try
                {
                    outline.objectReferenceValue = next == null ? null : FireworkImageOutlineEditor.GetOrCreate(next);
                    outlineError = null;
                }
                catch (Exception exception) when (exception is InvalidOperationException or IOException)
                {
                    outlineError = exception.Message;
                }
            }

            if (source != null || pattern != null || mixed)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (source != null && GUILayout.Button(new GUIContent("Rebuild Outline", "Refresh the shared outline after editing this PNG.")))
                    {
                        try { FireworkImageOutlineEditor.Rebuild(pattern); outlineError = null; }
                        catch (Exception exception) when (exception is InvalidOperationException or IOException)
                        { outlineError = exception.Message; }
                    }
                    if (GUILayout.Button("Use Built-in Pattern"))
                    {
                        outline.objectReferenceValue = null;
                        outlineError = null;
                    }
                }
            }

            if (!string.IsNullOrEmpty(outlineError)) EditorGUILayout.HelpBox(outlineError, MessageType.Warning);
            showOutlineAsset = EditorGUILayout.Foldout(showOutlineAsset, "Outline asset", true);
            if (showOutlineAsset) EditorGUILayout.PropertyField(outline);
        }
    }
}
