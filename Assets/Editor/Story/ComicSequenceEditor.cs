using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Inspector for <see cref="ComicSequence"/>: the normal fields, the length of the sequence, and an "Add cue" tool.
/// Cues are polymorphic (SerializeReference), which the default list UI can't create, so new cues of any type
/// (including ones added in future chapters) are added here.
/// </summary>
[CustomEditor(typeof(ComicSequence))]
public class ComicSequenceEditor : Editor
{
    private int pageIndex, typeIndex;
    private Type[] types;
    private string[] typeNames;

    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        var seq = (ComicSequence)target;

        EditorGUILayout.Space(10f);
        float total = seq.startDelay;
        foreach (var p in seq.pages) total += p.duration + (p.exit == ComicPageExit.None ? 0f : p.exitDuration);
        EditorGUILayout.HelpBox($"{seq.pages.Count} pages, {total:0.0} s. Cues start 'At' seconds after their page starts. " +
                                "Built from code by Platformer3D > Story > 1. Build Chapter 01 Story: re-running it replaces hand edits.", MessageType.Info);

        if (types == null)
        {
            var list = new List<Type>();
            foreach (var t in TypeCache.GetTypesDerivedFrom<ComicCue>()) if (!t.IsAbstract && !t.IsGenericType) list.Add(t);
            list.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
            types = list.ToArray();
            typeNames = new string[types.Length];
            for (int i = 0; i < types.Length; i++) typeNames[i] = ObjectNames.NicifyVariableName(types[i].Name.Replace("Comic", "").Replace("Cue", ""));
        }
        if (seq.pages.Count == 0 || types.Length == 0) return;

        EditorGUILayout.LabelField("Add a cue", EditorStyles.boldLabel);
        var pageNames = new string[seq.pages.Count];
        for (int i = 0; i < pageNames.Length; i++) pageNames[i] = $"{i:00} {seq.pages[i].name}";
        pageIndex = Mathf.Clamp(EditorGUILayout.Popup("Page", pageIndex, pageNames), 0, pageNames.Length - 1);
        typeIndex = Mathf.Clamp(EditorGUILayout.Popup("Cue type", typeIndex, typeNames), 0, typeNames.Length - 1);
        if (GUILayout.Button("Add cue to page"))
        {
            Undo.RecordObject(seq, "Add comic cue");
            seq.pages[pageIndex].cues.Add((ComicCue)Activator.CreateInstance(types[typeIndex]));
            EditorUtility.SetDirty(seq);
        }
    }
}
