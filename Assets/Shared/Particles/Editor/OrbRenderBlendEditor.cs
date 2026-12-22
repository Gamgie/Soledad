using System.Collections.Generic;
using Oxipital;
using UnityEditor;
using UnityEngine;

namespace Soledad
{
    /// <summary>
    /// Inspector of <see cref="OrbRenderBlend"/> (create B from A, copy A's settings to B) and the Play mode sync:
    /// when A is changed in the Editor (its dirty count moves: Inspector, Keep Play Values), its settings but the
    /// Appearance section go to B.
    /// </summary>
    [CustomEditor(typeof(OrbRenderBlend))]
    public class OrbRenderBlendEditor : Editor
    {
        // OrbGroup's Appearance section: B keeps its own. dancerIntensity is split by the blend.
        static readonly HashSet<string> Excluded = new()
        {
            "m_Script", "dancerIntensity",
            "color", "colorLife", "colorLifeRange", "colorOverLife", "colorLifeBlend", "colorSpeed", "colorSpeedRange",
            "colorOverSpeed", "colorSpeedBlend", "colorMaxSpeed", "alpha", "hdrMultiplier", "alphaSpeedThreshold",
            "textureOpacity", "particleSize", "particleHyperSize", "particleSizeOut", "renderType", "particleMesh",
            "meshOpacity", "meshColorIntensity", "lightIntensity", "metallic", "smoothness", "textureFolderPath",
            "textureName", "useSpoutTexture", "spoutTexture", "transparentMaterial", "opaqueMaterial",
            "renderTransition", "renderTransitionMode",
        };

        /// <summary>Copies A's visible plain settings (numbers, switches, vectors, curves, names) to B, but the look.</summary>
        public static int CopySettings(OrbGroup a, OrbGroup b, bool undo)
        {
            var from = new SerializedObject(a);
            var to = new SerializedObject(b);
            int copied = 0;
            var it = from.GetIterator();
            for (bool enter = true; it.NextVisible(enter); enter = false)
            {
                if (Excluded.Contains(it.name)) continue;
                switch (it.propertyType)
                {
                    case SerializedPropertyType.Float:
                    case SerializedPropertyType.Integer:
                    case SerializedPropertyType.Boolean:
                    case SerializedPropertyType.Enum:
                    case SerializedPropertyType.String:
                    case SerializedPropertyType.Vector2:
                    case SerializedPropertyType.Vector3:
                    case SerializedPropertyType.Vector4:
                    case SerializedPropertyType.AnimationCurve:
                        to.CopyFromSerializedProperty(it);
                        copied++;
                        break;
                }
            }
            if (undo) to.ApplyModifiedProperties();
            else to.ApplyModifiedPropertiesWithoutUndo();
            return copied;
        }

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            var blend = (OrbRenderBlend)target;
            EditorGUILayout.Space();
            using (new EditorGUI.DisabledScope(blend.groupA == null))
            {
                if (GUILayout.Button(new GUIContent("Create B from A", "Duplicates A next to it (same parent, Transform and patterns), " +
                    "named A + \" B\", intensity 0, and makes it B. Then give B its own look in its Appearance section.")))
                    CreateB(blend);
            }
            using (new EditorGUI.DisabledScope(blend.groupA == null || blend.groupB == null))
            {
                if (GUILayout.Button(new GUIContent("Copy A's settings to B", "Every setting of A but its Appearance section and dancer intensity.")))
                {
                    int n = CopySettings(blend.groupA, blend.groupB, true);
                    Debug.Log($"OrbRenderBlend: {n} settings copied from {blend.groupA.name} to {blend.groupB.name}.", blend.groupB);
                }
            }
        }

        public static void CreateB(OrbRenderBlend blend)
        {
            var a = blend.groupA;
            // Duplicated like Edit > Duplicate, so a prefab instance (Core's Orb Group) stays one, with A's overrides
            var selection = Selection.objects;
            Selection.activeGameObject = a.gameObject;
            Unsupported.DuplicateGameObjectsUsingPasteboard();
            var copy = Selection.activeGameObject;
            Selection.objects = selection;
            if (copy == null || copy == a.gameObject) return;
            copy.name = a.name + " B";
            copy.transform.SetSiblingIndex(a.transform.GetSiblingIndex() + 1);
            var b = copy.GetComponent<OrbGroup>();
            Undo.RecordObject(b, "Create Orb Group B");
            b.dancerIntensity = 0f;
            EditorUtility.SetDirty(b);
            Undo.RecordObject(blend, "Create Orb Group B");
            blend.groupB = b;
            EditorUtility.SetDirty(blend);
        }

        // Play mode sync of A's settings to B, when A changed in the Editor
        [InitializeOnLoadMethod]
        static void Init() => EditorApplication.update += Sync;

        static readonly Dictionary<OrbGroup, int> DirtyCounts = new();

        static void Sync()
        {
            if (!EditorApplication.isPlaying)
            {
                if (DirtyCounts.Count > 0) DirtyCounts.Clear();
                return;
            }
            foreach (var blend in OrbRenderBlend.Enabled)
            {
                if (blend == null || !blend.syncSettings || blend.groupA == null || blend.groupB == null) continue;
                int count = EditorUtility.GetDirtyCount(blend.groupA);
                if (DirtyCounts.TryGetValue(blend.groupA, out int last) && last == count) continue;
                DirtyCounts[blend.groupA] = count;
                CopySettings(blend.groupA, blend.groupB, false);
            }
        }
    }
}
