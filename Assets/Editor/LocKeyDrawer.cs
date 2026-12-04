#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

// Zeichnet Felder mit [LocKey]: Textfeld, Knopf "..." (Liste aller Texte), Knopf "+" (neuer Text)
// und darunter die deutsche Vorschau, wenn "@schluessel" eingetragen ist.
[CustomPropertyDrawer(typeof(LocKeyAttribute))]
public class LocKeyDrawer : PropertyDrawer
{
    private static bool HasPreview(SerializedProperty p)
    {
        return p.propertyType == SerializedPropertyType.String &&
               !string.IsNullOrEmpty(p.stringValue) && p.stringValue[0] == '@';
    }

    public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
    {
        float line = EditorGUIUtility.singleLineHeight;
        return HasPreview(property) ? line * 2f + 2f : line;
    }

    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        if (property.propertyType != SerializedPropertyType.String)
        {
            EditorGUI.LabelField(position, label.text, "[LocKey] only works on text fields.");
            return;
        }

        float line = EditorGUIUtility.singleLineHeight;
        float button = 24f;

        Rect field = new Rect(position.x, position.y, position.width - button * 2f - 4f, line);
        Rect pick = new Rect(field.xMax + 2f, position.y, button, line);
        Rect add = new Rect(pick.xMax + 2f, position.y, button, line);

        EditorGUI.BeginProperty(position, label, property);
        EditorGUI.BeginChangeCheck();
        string text = EditorGUI.TextField(field, label, property.stringValue);

        if (EditorGUI.EndChangeCheck())
            property.stringValue = text;

        EditorGUI.EndProperty();

        if (GUI.Button(pick, new GUIContent("...", "Pick a text from the list")))
        {
            SerializedObject so = property.serializedObject;
            string path = property.propertyPath;

            PopupWindow.Show(pick, new LocKeyPopup(key =>
            {
                so.Update();
                SerializedProperty sp = so.FindProperty(path);

                if (sp != null)
                {
                    sp.stringValue = "@" + key;
                    so.ApplyModifiedProperties();
                }
            }));
        }

        if (GUI.Button(add, new GUIContent("+", "Create a new text in the 'Texts' window")))
        {
            string current = property.stringValue;
            LocalizationWindow.OpenNew(!string.IsNullOrEmpty(current) && current[0] == '@' ? current.Substring(1) : "");
        }

        if (HasPreview(property))
        {
            Rect preview = new Rect(position.x + EditorGUIUtility.labelWidth, position.y + line + 2f,
                                    position.width - EditorGUIUtility.labelWidth, line);

            LocData.Row r = LocData.Find(property.stringValue.Substring(1));
            GUIStyle style = new GUIStyle(EditorStyles.miniLabel);

            if (r == null)
            {
                style.normal.textColor = new Color(0.9f, 0.3f, 0.3f);
                GUI.Label(preview, "Key not found", style);
            }
            else
            {
                GUI.Label(preview, new GUIContent("-> " + LocData.Preview(r), LocData.Preview(r).Replace("\\n", "\n")), style);
            }
        }
    }
}
#endif