using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Timeline;

namespace Soledad
{
    /// <summary>
    /// <see cref="Film.record"/> works like an armed record button: arm it, Play renders, and when Play stops it is
    /// disarmed (record off, Recorder tracks muted again), so the next Play is a preview and cannot overwrite the
    /// frames just written. The armed state is never saved: a scene is always written with record off (put back on
    /// right after the save while armed), so Unity never reopens armed, and disarming needs no save.
    /// </summary>
    [InitializeOnLoad]
    static class FilmRecordDisarm
    {
        const string ArmedKey = "Soledad.FilmRecordDisarm.Armed";
        static readonly List<Film> _rearm = new List<Film>();

        static FilmRecordDisarm()
        {
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorSceneManager.sceneSaving += OnSceneSaving;
            EditorSceneManager.sceneSaved += OnSceneSaved;
        }

        static void OnPlayModeChanged(PlayModeStateChange change)
        {
            switch (change)
            {
                case PlayModeStateChange.ExitingEditMode:
                case PlayModeStateChange.EnteredPlayMode:
                case PlayModeStateChange.ExitingPlayMode:
                    // Armed when Play started or when it stopped (armed during the session)
                    if (AnyArmed()) SessionState.SetBool(ArmedKey, true);
                    break;
                case PlayModeStateChange.EnteredEditMode:
                    // Again over the next updates: Unity can restore the scene from its Play backup (armed) after
                    // this event (seen in tests). A delayCall registered here never ran.
                    if (SessionState.GetBool(ArmedKey, false))
                    {
                        Disarm();
                        _watchUntil = 0;
                        EditorApplication.update -= DisarmOnNextUpdate;
                        EditorApplication.update += DisarmOnNextUpdate;
                    }
                    SessionState.EraseBool(ArmedKey);
                    break;
            }
        }

        static bool AnyArmed()
        {
            foreach (var film in Object.FindObjectsByType<Film>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (film.record) return true;
            return false;
        }

        static double _watchUntil;

        // Keeps disarming for two seconds: the restore from the Play backup comes one or more updates later
        static void DisarmOnNextUpdate()
        {
            if (_watchUntil == 0) _watchUntil = EditorApplication.timeSinceStartup + 2;
            Disarm();
            if (EditorApplication.timeSinceStartup < _watchUntil) return;
            EditorApplication.update -= DisarmOnNextUpdate;
            _watchUntil = 0;
        }

        static void Disarm()
        {
            foreach (var film in Object.FindObjectsByType<Film>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (!film.record) continue;
                film.record = false; // the saved scene already has it off: nothing to save
                film.Apply();        // mutes the Recorder tracks again
                foreach (var timeline in film.GetComponentsInChildren<FilmTimeline>(true))
                    if (timeline.director != null && timeline.director.playableAsset is TimelineAsset asset)
                        AssetDatabase.SaveAssetIfDirty(asset);
                Debug.Log("Film: record disarmed after the recorded Play session.", film);
            }
        }

        static void OnSceneSaving(Scene scene, string path)
        {
            if (Application.isPlaying) return;
            foreach (var film in Object.FindObjectsByType<Film>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (film.record && film.gameObject.scene == scene)
                {
                    film.record = false;
                    _rearm.Add(film);
                }
        }

        static void OnSceneSaved(Scene scene)
        {
            for (int i = _rearm.Count - 1; i >= 0; i--)
            {
                var film = _rearm[i];
                if (film == null) { _rearm.RemoveAt(i); continue; }
                if (film.gameObject.scene != scene) continue;
                film.record = true;
                _rearm.RemoveAt(i);
            }
        }
    }

    /// <summary>Film inspector: the record switch as an Arm button (red while armed).</summary>
    [CustomEditor(typeof(Film))]
    class FilmEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            var record = serializedObject.FindProperty("record");

            var color = GUI.backgroundColor;
            if (record.boolValue) GUI.backgroundColor = new Color(1f, 0.35f, 0.35f);
            string label = record.boolValue ? "● Record armed (disarms when Play stops)" : "Arm Record";
            if (GUILayout.Button(label, GUILayout.Height(28))) record.boolValue = !record.boolValue;
            GUI.backgroundColor = color;
            if (!record.boolValue)
                EditorGUILayout.HelpBox("Play is a preview: nothing is written. Arm Record to render the shown act's Timeline; it disarms itself when Play stops.", MessageType.None);
            EditorGUILayout.Space();

            DrawPropertiesExcluding(serializedObject, "m_Script", "record");
            serializedObject.ApplyModifiedProperties();
        }
    }
}
