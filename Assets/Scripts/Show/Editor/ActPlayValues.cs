using System;
using System.Collections.Generic;
using System.Linq;
using Oxipital;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Soledad
{
    /// <summary>
    /// Keeps what was tuned in Play mode on an act's own Oxipital groups (Orb, Force and Light Groups under the act, with
    /// their dance patterns and their Transform): they only run in Play mode, so they are tuned there, and Unity drops
    /// Play mode changes. An act marked in Play mode (Keep Play Values, Act inspector) has its groups read when Play
    /// stops, and written back into the act scene once in Edit mode (undoable; save the scene to keep them).
    /// Only the fields shown in the Inspector are written: runtime state (HideInInspector) keeps its scene value.
    /// </summary>
    [InitializeOnLoad]
    static class ActPlayValues
    {
        const string MarkedKey = "Soledad.ActPlayValues.Marked";
        const string DataKey = "Soledad.ActPlayValues.Data";

        [Serializable]
        class Entry
        {
            public string act, path, type, json;
            public int index;
            public bool transform;
            public Vector3 position, scale;
            public Quaternion rotation;
        }

        [Serializable]
        class Snapshot
        {
            public List<Entry> entries = new List<Entry>();
        }

        static ActPlayValues()
        {
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        static HashSet<string> Marked()
        {
            string s = SessionState.GetString(MarkedKey, "");
            return new HashSet<string>(s.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries));
        }

        public static bool IsMarked(Act act) => Marked().Contains(act.gameObject.name);

        public static void SetMarked(Act act, bool marked)
        {
            var set = Marked();
            if (marked) set.Add(act.gameObject.name);
            else set.Remove(act.gameObject.name);
            SessionState.SetString(MarkedKey, string.Join("\n", set));
        }

        /// <summary>The objects of the act's own Oxipital groups (each object carrying an Orb, Force or Light Group).</summary>
        public static List<GameObject> GroupObjects(Act act)
        {
            var result = new List<GameObject>();
            foreach (var mb in act.GetComponentsInChildren<MonoBehaviour>(true))
                if (mb is IDancerGroup && !result.Contains(mb.gameObject)) result.Add(mb.gameObject);
            return result;
        }

        static void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.ExitingPlayMode) Capture();
            else if (change == PlayModeStateChange.EnteredEditMode) Apply();
        }

        static void Capture()
        {
            var marked = Marked();
            SessionState.EraseString(MarkedKey);
            if (marked.Count == 0) return;

            var snapshot = new Snapshot();
            foreach (var act in Object.FindObjectsByType<Act>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (!marked.Contains(act.gameObject.name)) continue;
                foreach (var go in GroupObjects(act))
                {
                    string path = RelativePath(act.transform, go.transform);
                    var t = go.transform;
                    snapshot.entries.Add(new Entry
                    {
                        act = act.gameObject.name, path = path, transform = true,
                        position = t.localPosition, rotation = t.localRotation, scale = t.localScale,
                    });
                    foreach (var group in OxipitalComponents(go))
                    {
                        var type = group.GetType();
                        snapshot.entries.Add(new Entry
                        {
                            act = act.gameObject.name, path = path, type = type.AssemblyQualifiedName,
                            index = IndexOfType(go, group), json = EditorJsonUtility.ToJson(group),
                        });
                    }
                }
            }
            SessionState.SetString(DataKey, JsonUtility.ToJson(snapshot));
        }

        static void Apply()
        {
            string data = SessionState.GetString(DataKey, "");
            SessionState.EraseString(DataKey);
            if (string.IsNullOrEmpty(data)) return;
            var snapshot = JsonUtility.FromJson<Snapshot>(data);
            if (snapshot == null || snapshot.entries.Count == 0) return;

            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName("Keep Play Values");
            foreach (var actName in snapshot.entries.Select(e => e.act).Distinct())
            {
                var act = FindActInEditMode(actName);
                if (act == null)
                {
                    Debug.LogWarning($"Keep Play Values: the act scene {actName} could not be opened, its Play values are lost.");
                    continue;
                }
                int written = 0;
                foreach (var e in snapshot.entries.Where(e => e.act == actName))
                {
                    var t = string.IsNullOrEmpty(e.path) ? act.transform : act.transform.Find(e.path);
                    if (t == null)
                    {
                        Debug.LogWarning($"Keep Play Values: {actName}/{e.path} not found in the act scene.");
                        continue;
                    }
                    if (e.transform)
                    {
                        Undo.RecordObject(t, "Keep Play Values");
                        t.localPosition = e.position;
                        t.localRotation = e.rotation;
                        t.localScale = e.scale;
                        PrefabUtility.RecordPrefabInstancePropertyModifications(t);
                        continue;
                    }
                    var type = Type.GetType(e.type);
                    var component = type == null ? null : ComponentOfType(t.gameObject, type, e.index);
                    if (component == null)
                    {
                        Debug.LogWarning($"Keep Play Values: no {e.type} on {actName}/{e.path}.");
                        continue;
                    }
                    Overwrite(component, e.json);
                    written++;
                }
                EditorSceneManager.MarkSceneDirty(act.gameObject.scene);
                Debug.Log($"Keep Play Values: {written} components of {actName} set to their Play mode values (save the scene {act.gameObject.scene.name} to keep them).", act);
            }
        }

        // The visible fields take the Play values; hidden ones (runtime state) and references the Play values lost
        // (objects that only existed in Play mode) keep the scene's.
        static void Overwrite(Component component, string json)
        {
            var so = new SerializedObject(component);
            var visible = new HashSet<string>();
            var it = so.GetIterator();
            for (bool enter = true; it.NextVisible(enter); enter = false) visible.Add(it.propertyPath);

            var kept = new List<(string path, object value)>();
            var refs = new List<(string path, Object value)>();
            it = so.GetIterator();
            for (bool enter = true; it.Next(enter); enter = false)
            {
                if (it.propertyPath == "m_Script") continue;
                if (!visible.Contains(it.propertyPath))
                {
                    try { kept.Add((it.propertyPath, it.boxedValue)); }
                    catch (Exception) { }
                }
                else if (it.propertyType == SerializedPropertyType.ObjectReference && it.objectReferenceValue != null)
                    refs.Add((it.propertyPath, it.objectReferenceValue));
            }

            Undo.RecordObject(component, "Keep Play Values");
            EditorJsonUtility.FromJsonOverwrite(json, component);

            so.Update();
            foreach (var (path, value) in kept)
            {
                var p = so.FindProperty(path);
                if (p == null) continue;
                try { p.boxedValue = value; }
                catch (Exception) { }
            }
            foreach (var (path, value) in refs)
            {
                var p = so.FindProperty(path);
                if (p != null && p.objectReferenceValue == null) p.objectReferenceValue = value;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.RecordPrefabInstancePropertyModifications(component);
        }

        static Act FindActInEditMode(string actName)
        {
            foreach (var act in Object.FindObjectsByType<Act>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (act.gameObject.name == actName && act.transform.parent == null) return act;

            // The act was loaded by ShowController without its scene open in the Editor: open it next to the main scene
            string guid = AssetDatabase.FindAssets($"t:Scene {actName}")
                .FirstOrDefault(g => System.IO.Path.GetFileNameWithoutExtension(AssetDatabase.GUIDToAssetPath(g)) == actName);
            if (guid == null) return null;
            var scene = EditorSceneManager.OpenScene(AssetDatabase.GUIDToAssetPath(guid), OpenSceneMode.Additive);
            foreach (var root in scene.GetRootGameObjects())
                if (root.name == actName && root.TryGetComponent(out Act act)) return act;
            return null;
        }

        static IEnumerable<MonoBehaviour> OxipitalComponents(GameObject go) =>
            go.GetComponents<MonoBehaviour>().Where(c => c != null && c.GetType().Namespace == "Oxipital");

        static int IndexOfType(GameObject go, Component c)
        {
            var all = go.GetComponents(c.GetType());
            return Array.IndexOf(all, c);
        }

        static Component ComponentOfType(GameObject go, Type type, int index)
        {
            var all = go.GetComponents(type);
            return index >= 0 && index < all.Length ? all[index] : null;
        }

        static string RelativePath(Transform root, Transform t)
        {
            if (t == root) return "";
            var parts = new List<string>();
            for (; t != null && t != root; t = t.parent) parts.Add(t.name);
            parts.Reverse();
            return string.Join("/", parts);
        }
    }

    /// <summary>Act inspector: Keep Play Values (Play mode) for the act's own Oxipital groups.</summary>
    [CustomEditor(typeof(Act))]
    class ActEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            var act = (Act)target;
            var groups = ActPlayValues.GroupObjects(act);
            if (groups.Count == 0) return;

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Act groups", EditorStyles.boldLabel);
            foreach (var go in groups) EditorGUILayout.LabelField("  " + go.name);

            if (!Application.isPlaying)
            {
                EditorGUILayout.HelpBox("The act's Orb, Force and Light Groups only run in Play mode: tune them there, then Keep Play Values to write them back into the act scene when Play stops.", MessageType.None);
                return;
            }

            bool marked = ActPlayValues.IsMarked(act);
            var color = GUI.backgroundColor;
            if (marked) GUI.backgroundColor = new Color(0.45f, 0.85f, 0.45f);
            if (GUILayout.Button(marked ? "Values kept on stop (click to cancel)" : "Keep Play Values", GUILayout.Height(26)))
                ActPlayValues.SetMarked(act, !marked);
            GUI.backgroundColor = color;
            if (marked) EditorGUILayout.HelpBox("When Play stops, the values these groups have then are written into the act scene. Save it afterwards.", MessageType.Info);
        }
    }
}
