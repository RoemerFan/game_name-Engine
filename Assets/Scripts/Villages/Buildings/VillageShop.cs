using System;
using System.Collections.Generic;
using UnityEngine;

// =====================================================================
//  VillageShop: der DORFLADEN. Ein Tresen, an dem man mit E ein Kaufmenue oeffnet und Waren gegen Geld bekommt
//  (Dieselkanister, leere Kanister, Kohle, Holzkohle, Werkzeuge ...). Die gekaufte Ware erscheint als echter Gegenstand
//  am Ausgabepunkt auf dem Tresen.
//
//  EINRICHTEN:
//   1. Leeres Objekt (oder Tresen-Modell) beim Dorf, dieses Skript drauf, ein Collider damit man ihn anvisieren kann.
//   2. Unter "Waren" die Eintraege anlegen. Jeder Eintrag braucht ein Prefab (z. B. den Kanister) und einen Preis.
//      Namen und Preise stehen hier im Inspector (Lager ist unbegrenzt, Preis fest).
//      - Dieselkanister:  Prefab = Kanister, "Liters" = 10 (voll)
//      - Leerer Kanister: Prefab = Kanister, "Liters" = 0
//      - Kohle:           Prefab = Kohlestueck, Art = Coal
//   3. "Spawn Point": leeres Kind-Objekt ueber dem Tresen. Leer = 1 m vor und 1 m ueber dem Tresen.
//   4. Alle Gegenstaende muessen im SaveSystem > Item Prefabs eingetragen sein (wie die anderen losen Gegenstaende).
//
//  Mehrspieler: Das Fuellen der Kanister (Liter) funktioniert nur beim Host; Mitspieler koennen Kanister
//  nicht kaufen (Hinweis im Menue). Andere Waren kaufen alle.
// =====================================================================
public class VillageShop : MonoBehaviour, IInteractable
{
    [Serializable]
    public class ShopItem
    {
        [Tooltip("Name in der Liste (Text, wird nicht uebersetzt).")]
        public string displayName = "Dieselkanister (10 l)";
        [Tooltip("Der Gegenstand, der erscheint.")]
        public GameObject prefab;
        [Tooltip("Preis pro Stueck.")]
        public float price = 40f;
        [Tooltip("Art des Gegenstands (bei Kohle 'Coal', bei Holzkohle 'Charcoal' ...). Bei Kanistern egal.")]
        public ItemKind kind = ItemKind.Coal;
        [Tooltip("Nur bei Kanistern: Fuellstand in Litern beim Kauf (0 = leer).")]
        public float liters = 10f;
        [Tooltip("Ist das Prefab ein Kanister? Dann wird der Fuellstand gesetzt.")]
        public bool isCanister = false;
    }

    public static bool IsOpen { get; private set; }

    [Header("Waren")]
    public List<ShopItem> items = new List<ShopItem>
    {
        new ShopItem { displayName = "Dieselkanister (10 l)", price = 40f, isCanister = true, liters = 10f },
        new ShopItem { displayName = "Leerer Kanister", price = 8f, isCanister = true, liters = 0f },
        new ShopItem { displayName = "Kohle", price = 6f, kind = ItemKind.Coal }
    };

    [Header("Ort")]
    [Tooltip("Hier erscheint die gekaufte Ware. Leer = 1 m vor und 1 m ueber dem Tresen.")]
    public Transform spawnPoint;

    private FirstPersonController frozen;
    private Vector2 scroll;
    private string message = "";
    private float messageUntil;

    // ---------- Bedienung ----------

    public string GetPrompt()
    {
        return Loc.T("shop.prompt");
    }

    public void Interact()
    {
        if (IsOpen)
            return;

        frozen = FindObjectOfType<FirstPersonController>();

        if (frozen != null)
            frozen.enabled = false;

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        IsOpen = true;
        message = "";
    }

    private void CloseWindow()
    {
        IsOpen = false;

        if (frozen != null)
            frozen.enabled = true;

        frozen = null;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    private void OnDisable()
    {
        if (IsOpen && frozen != null)
            CloseWindow();
    }

    private void Update()
    {
        if (IsOpen && (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.E)))
            CloseWindow();
    }

    // ---------- Kaufen ----------

    private void Buy(ShopItem item)
    {
        if (item.prefab == null)
        {
            Say(Loc.T("shop.error.noprefab"));
            return;
        }

        // Kanister mit Fuellstand kann nur der Host herstellen.
        if (item.isCanister && NetSync.IsClient)
        {
            Say(Loc.T("shop.error.hostonly"));
            return;
        }

        if (!PlayerWallet.TrySpend(item.price))
        {
            Say(Loc.T("shop.error.nomoney"));
            return;
        }

        Vector3 position = spawnPoint != null
            ? spawnPoint.position
            : transform.position + transform.forward * 1f + Vector3.up * 1f;

        GameObject go = NetItems.Spawn(item.prefab, position, Quaternion.identity, Vector3.zero, item.kind, "", 0f, false);

        if (item.isCanister && go != null)
        {
            FuelCanister canister = go.GetComponent<FuelCanister>();

            if (canister != null)
                canister.Liters = item.liters;
        }

        Say(Loc.T("shop.bought", item.displayName));
    }

    private void Say(string text)
    {
        message = text;
        messageUntil = Time.unscaledTime + 3f;
    }

    // ---------- Fenster ----------

    private void OnGUI()
    {
        if (!IsOpen || frozen == null)
            return;

        GUI.skin.label.richText = true;
        float scale = Mathf.Max(0.75f, Screen.height / 900f);
        GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));

        float vw = Screen.width / scale;
        float vh = Screen.height / scale;
        float w = Mathf.Min(560f, vw - 40f);
        float h = Mathf.Min(480f, vh - 40f);
        Rect r = new Rect((vw - w) * 0.5f, (vh - h) * 0.5f, w, h);

        GUI.Box(r, "");
        GUILayout.BeginArea(new Rect(r.x + 12f, r.y + 10f, r.width - 24f, r.height - 20f));

        GUILayout.BeginHorizontal();
        GUILayout.Label("<b>" + Loc.T("shop.title") + "</b>");
        GUILayout.FlexibleSpace();
        GUILayout.Label(Loc.T("work.money", Mathf.RoundToInt(PlayerWallet.Money)));

        if (GUILayout.Button(Loc.T("work.close"), GUILayout.Width(90f)))
        {
            CloseWindow();
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
            return;
        }

        GUILayout.EndHorizontal();
        GUILayout.Space(8f);

        scroll = GUILayout.BeginScrollView(scroll);

        foreach (ShopItem item in items)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(item.displayName, GUILayout.Width(w * 0.55f));
            GUILayout.FlexibleSpace();
            GUILayout.Label(Mathf.RoundToInt(item.price).ToString(), GUILayout.Width(60f));

            GUI.enabled = PlayerWallet.Money >= item.price;

            if (GUILayout.Button(Loc.T("shop.buy"), GUILayout.Width(90f)))
                Buy(item);

            GUI.enabled = true;
            GUILayout.EndHorizontal();
        }

        GUILayout.EndScrollView();

        if (Time.unscaledTime < messageUntil)
            GUILayout.Label(message);

        GUILayout.EndArea();
    }
}