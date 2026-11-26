using System;
using Recharge.ModApi;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Small in-menu dialogs for the save picker: a stats popup opened by clicking a
// save, and a text-entry popup used both for renaming and for naming a new save.
// They are built from PanelWidgets and the pause menu's own panel sprite/font,
// drawn over the main menu panel, and dismissable with Close, Escape or a click
// on the dimmed area outside the box.
internal static class MapSaveDialogs
{
    private const string OverlayName = "NavigatorDialogOverlay";

    public static bool IsOpen(pauseMenuScript menu)
    {
        var main = PauseMenuHelper.MainBit(menu);
        return main != null && main.transform.Find(OverlayName) != null;
    }

    public static void Close(pauseMenuScript menu)
    {
        var main = PauseMenuHelper.MainBit(menu);
        var overlay = main != null ? main.transform.Find(OverlayName) : null;
        if (overlay == null) return;
        try { UnityEngine.Object.Destroy(overlay.gameObject); }
        catch (Exception e) { Debug.LogWarning("[RechargeMaps] closing dialog: " + e.Message); }
    }

    public static void OpenStats(pauseMenuScript menu, string title, string subtitle, SaveStats stats, Action play, Action rename)
    {
        if (stats == null) stats = new SaveStats();
        var overlay = Begin(menu, null, new Vector2(640f, 590f));
        if (overlay == null) return;
        var font = FontOf(menu);

        Title(overlay, font, "Save: " + (string.IsNullOrWhiteSpace(title) ? "save" : title.Trim()), subtitle, 260f, 228f);
        PanelWidgets.CreateDivider(overlay, new Vector2(0f, 205f), 580f);

        float y = 175f;
        Line(overlay, font, ref y, "Playtime: " + stats.Playtime);
        Line(overlay, font, ref y, "Player / checkpoint: " + stats.Position);
        Line(overlay, font, ref y, "Camera: " + stats.Camera);
        Line(overlay, font, ref y, "Currencies: " + stats.Currencies, 40f);
        Line(overlay, font, ref y, "Upgrades: " + stats.Upgrades, 40f);
        Line(overlay, font, ref y, "Abilities: " + stats.Abilities);
        Line(overlay, font, ref y, "Progress: " + stats.Progress);
        Line(overlay, font, ref y, "Last played: " + stats.LastPlayed);
        Line(overlay, font, ref y, "Save file: " + (stats.HasSave ? stats.Folder : "none yet - starting will create one"));

        var buttons = PanelWidgets.CreateContainer(overlay, "DialogButtons", new Vector2(0f, -210f));
        Action dismiss = () => Close(menu);
        var playButton = MakeButton(buttons, font, "PlaySave", new Vector2(-190f, 0f), "Play", () => { Close(menu); play?.Invoke(); });
        var renameButton = MakeButton(buttons, font, "RenameSave", Vector2.zero, "Rename", () => { Close(menu); rename?.Invoke(); });
        MakeButton(buttons, font, "CloseSave", new Vector2(190f, 0f), "Close", dismiss);
        if (play == null) UnityEngine.Object.Destroy(playButton);
        if (rename == null) UnityEngine.Object.Destroy(renameButton);
    }

    public static void OpenName(pauseMenuScript menu, string title, string subtitle, string initial, Action<string> onSave, Action onCancel)
    {
        var confirmed = false;
        // Escape / click-out are a Cancel too: for a new save the caller still
        // needs to start the map, using the fallback name.
        Action cancel = () =>
        {
            if (confirmed) return;
            confirmed = true;
            Close(menu);
            onCancel?.Invoke();
        };
        var overlay = Begin(menu, cancel, new Vector2(640f, 350f));
        if (overlay == null) return;
        var font = FontOf(menu);

        Title(overlay, font, title, subtitle, 130f, 98f);
        var hint = PanelWidgets.CreateLabel(overlay, font, new Vector2(0f, 60f), new Vector2(540f, 26f),
            "Enter a name for this save (Enter to confirm)", 14f, new Color(1f, 1f, 1f, 0.65f));
        hint.raycastTarget = false;

        var input = PanelWidgets.CreateInputField(overlay, font, new Vector2(0f, 10f), new Vector2(520f, 46f), "Save name", 20f);
        input.name = "SaveNameInput";
        input.characterLimit = 48;
        input.text = initial ?? "";

        Action<string> confirm = value =>
        {
            if (confirmed) return;
            confirmed = true;
            var name = SaveNames.Sanitize(value);
            Close(menu);
            onSave?.Invoke(name);
        };
        input.onSubmit.AddListener(new UnityEngine.Events.UnityAction<string>(confirm));

        var buttons = PanelWidgets.CreateContainer(overlay, "DialogButtons", new Vector2(0f, -80f));
        var saveButton = MakeButton(buttons, font, "SaveName", new Vector2(95f, 0f), "Save", () => confirm(input.text));
        MakeButton(buttons, font, "CancelName", new Vector2(-95f, 0f), "Cancel", cancel);
        if (saveButton != null)
        {
            saveButton.interactable = true;
            try
            {
                input.Select();
                input.ActivateInputField();
                if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(input.gameObject);
            }
            catch (Exception e) { Debug.LogWarning("[RechargeMaps] focusing save-name field: " + e.Message); }
        }
    }

    // Dimmed click-catcher over the menu panel, with a themed box on top.
    private static RectTransform Begin(pauseMenuScript menu, Action onDismiss, Vector2 boxSize)
    {
        Close(menu);
        var main = PauseMenuHelper.MainBit(menu);
        if (main == null) { Debug.LogWarning("[RechargeMaps] no pause menu panel for dialog"); return null; }

        var go = new GameObject(OverlayName, typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(main.transform, false);
        go.transform.SetAsLastSibling();
        var rt = (RectTransform)go.transform;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        var image = go.GetComponent<Image>();
        image.color = new Color(0.02f, 0.02f, 0.04f, 0.78f);
        var back = go.GetComponent<Button>();
        back.targetGraphic = image;
        back.transition = Selectable.Transition.None;
        Action dismiss = () =>
        {
            if (onDismiss != null) onDismiss();
            else Close(menu);
        };
        back.onClick.AddListener(() => dismiss());
        var watcher = go.AddComponent<EscapeWatcher>();
        watcher.Menu = menu;
        watcher.OnDismiss = dismiss;

        var type = Image.Type.Simple;
        var sprite = PanelWidgets.FindPanelSprite(main.transform, out type);
        PanelWidgets.CreateBox(rt, Vector2.zero, boxSize, sprite, type);
        return rt;
    }

    private static TMP_FontAsset FontOf(pauseMenuScript menu)
    {
        var main = PauseMenuHelper.MainBit(menu);
        var tmp = main != null ? main.GetComponentInChildren<TMP_Text>(true) : null;
        return tmp != null ? tmp.font : TMP_Settings.defaultFontAsset;
    }

    private static void Title(RectTransform overlay, TMP_FontAsset font, string text, string subtitle, float titleY, float subtitleY)
    {
        var title = PanelWidgets.CreateLabel(overlay, font, new Vector2(0f, titleY), new Vector2(590f, 40f), text,
            24f, PanelWidgets.DefaultAccentColor);
        title.raycastTarget = false;
        var sub = PanelWidgets.CreateLabel(overlay, font, new Vector2(0f, subtitleY), new Vector2(590f, 24f), subtitle ?? "",
            13f, new Color(1f, 1f, 1f, 0.6f));
        sub.raycastTarget = false;
    }

    // Each row claims a fixed height so wrapped currency/upgrade lists can't
    // overlap the next line.
    private static void Line(RectTransform overlay, TMP_FontAsset font, ref float y, string text, float height = 28f)
    {
        var label = PanelWidgets.CreateLabel(overlay, font, new Vector2(0f, y), new Vector2(590f, height), text,
            16f, Color.white, TextAlignmentOptions.MidlineLeft);
        label.raycastTarget = false;
        label.textWrappingMode = TextWrappingModes.Normal;
        label.overflowMode = TextOverflowModes.Ellipsis;
        y -= height + 4f;
    }

    private static Button MakeButton(RectTransform parent, TMP_FontAsset font, string name, Vector2 pos, string label, Action onClick)
    {
        var go = PanelWidgets.CreateButton(parent, font, name, pos, new Vector2(160f, 44f), label, 18f);
        var tmp = go.transform.Find("Text (TMP)")?.GetComponent<TMP_Text>();
        if (tmp != null) tmp.raycastTarget = false;
        var btn = go.GetComponent<Button>();
        btn.onClick = new Button.ButtonClickedEvent();
        btn.onClick.AddListener(() => onClick?.Invoke());
        return btn;
    }

    // Escape closes the topmost dialog, not the picker underneath it.
    private sealed class EscapeWatcher : MonoBehaviour
    {
        public pauseMenuScript Menu;
        public Action OnDismiss;
        private void Update()
        {
            var kb = Keyboard.current;
            if (kb == null || !kb.escapeKey.wasPressedThisFrame) return;
            if (OnDismiss != null) OnDismiss();
            else Close(Menu);
        }
    }
}
