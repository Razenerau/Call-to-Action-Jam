using UnityEditor;
using UnityEngine;

// Shows a music slot (SoundManager > Music) on one line: the track, then its volume.
[CustomPropertyDrawer(typeof(MusicManager.Track))]
public class MusicTrackDrawer : PropertyDrawer
{
    public override float GetPropertyHeight(SerializedProperty property, GUIContent label) => EditorGUIUtility.singleLineHeight;

    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        label = EditorGUI.BeginProperty(position, label, property);
        Rect line = EditorGUI.PrefixLabel(position, GUIUtility.GetControlID(FocusType.Passive), label);
        int indent = EditorGUI.indentLevel;
        EditorGUI.indentLevel = 0;
        float half = (line.width - 6f) * 0.55f;
        var clip = new Rect(line.x, line.y, half, line.height);
        var volume = new Rect(line.x + half + 6f, line.y, line.width - half - 6f, line.height);
        EditorGUI.PropertyField(clip, property.FindPropertyRelative("Clip"), GUIContent.none);
        EditorGUI.PropertyField(volume, property.FindPropertyRelative("Volume"), GUIContent.none);
        EditorGUI.indentLevel = indent;
        EditorGUI.EndProperty();
    }
}
