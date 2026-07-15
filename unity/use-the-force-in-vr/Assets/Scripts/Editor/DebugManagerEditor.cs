using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(DebugManager))]
public class DebugManagerEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        GUILayout.Space(8);
        DebugManager dm = (DebugManager)target;
        if (GUILayout.Button("Start Debug")) dm.StartDebug();
        if (GUILayout.Button("Stop Debug")) dm.StopDebug();
    }
}
