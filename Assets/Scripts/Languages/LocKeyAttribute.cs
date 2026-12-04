using UnityEngine;

// Markiert ein Text-Feld im Inspector als "Uebersetzbarer Text".
// Neben dem Feld erscheinen zwei Knoepfe:
//   "..."  oeffnet eine durchsuchbare Liste aller vorhandenen Texte (der Eintrag wird als "@schluessel" eingetragen)
//   "+"    oeffnet das Fenster "Texte", um einen neuen Text anzulegen
// Darunter siehst du die deutsche Uebersetzung als Vorschau.
// Normaler Text ohne "@" bleibt unveraendert moeglich.
public class LocKeyAttribute : PropertyAttribute
{
}