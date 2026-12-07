using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using GTAG_NotificationLib;
using HarmonyLib;
using MalachiTemp.Backend;
using MalachiTemp.UI;
using UnityEngine;
using UnityEngine.UI;

namespace MalachisKeybinds
{
    // Adds a "Keybinds" tab to Malachis Menu's main page, modeled on ii's Stupid Menu's keybind system.
    //
    // How to use:
    //   1. Open the Keybinds tab and press a button's bind entry (for example "A Button: none").
    //   2. Leave the tab, go to any mod and press it. Instead of turning on, it gets bound to that button,
    //      and binding mode turns itself off. Each button holds one mod: binding another replaces it.
    //      Pressing the mod that's already bound unbinds it.
    // Then each press of that controller button turns the mod on or off.
    //
    // Binds are saved to Malachis_Menu_Reborn/Keybinds.txt, by each mod's name.
    [BepInPlugin("local.malachiskeybinds", "Malachis Keybinds", "1.3.0")]
    [BepInDependency("malachisreborn")]
    public class Plugin : BaseUnityPlugin
    {
        const string SaveFile = "Malachis_Menu_Reborn/Keybinds.txt";

        static readonly string[] Keys = { "A", "B", "X", "Y", "LG", "RG", "LT", "RT", "LJ", "RJ" };

        static readonly Dictionary<string, string> KeyNames = new Dictionary<string, string>
        {
            { "A", "A Button" },
            { "B", "B Button" },
            { "X", "X Button" },
            { "Y", "Y Button" },
            { "LG", "Left Grip" },
            { "RG", "Right Grip" },
            { "LT", "Left Trigger" },
            { "RT", "Right Trigger" },
            { "LJ", "Left Stick Click" },
            { "RJ", "Right Stick Click" },
        };

        // Controller button -> name of the mod bound to it, or null.
        static readonly Dictionary<string, string> binds = Keys.ToDictionary(k => k, k => (string)null);
        // Whether each button was held last frame, so a press is only counted once.
        static readonly Dictionary<string, bool> lastPressed = Keys.ToDictionary(k => k, k => false);

        internal static bool inTab;
        internal static readonly List<ButtonInfo> tabButtons = new List<ButtonInfo>();

        // The button a mod is currently being bound to; null when not binding.
        static string bindingKey;

        static ButtonInfo tabButton, exitButton, clearButton;
        static readonly Dictionary<string, ButtonInfo> bindButtons = new Dictionary<string, ButtonInfo>();

        // Keybind notifications, each shown for this many seconds.
        const float NotifySeconds = 3f;
        static readonly List<KeyValuePair<string, float>> notifications = new List<KeyValuePair<string, float>>(); // text, time it disappears
        static Text notifyText;
        static string shownText;

        static BepInEx.Logging.ManualLogSource log;
        static string lastError;

        void Awake()
        {
            log = Logger;
            BuildButtons();
            Load();
            UpdateButtons();
            new Harmony("local.malachiskeybinds").PatchAll(typeof(Plugin).Assembly);
            Logger.LogInfo("Added the Keybinds tab to Malachis Menu.");
        }

        static void BuildButtons()
        {
            // Opens and closes the tab, the same way the menu's own Settings button works.
            // Malachis runs an enabled button's method every frame, so it switches itself back off.
            tabButton = new ButtonInfo
            {
                buttonText = "Keybinds",
                method = () =>
                {
                    tabButton.enabled = false;
                    inTab = !inTab;
                    WristMenu.pageNumber = 0;
                    WristMenu.Refresh();
                },
                enabled = false,
                toolTip = "Go to Keybinds",
            };
            if (!WristMenu.buttons.Exists(b => b.buttonText == tabButton.buttonText))
                WristMenu.buttons.Add(tabButton);

            // The buttons inside the tab are handled in Update (see HandleTabButtons), not by their methods.
            exitButton = TabButton("Exit Keybinds", "Go to Main");
            clearButton = TabButton("Clear All Keybinds", "Removes every keybind");
            foreach (string k in Keys)
                bindButtons[k] = TabButton(KeyNames[k], ""); // text and tooltip set in UpdateButtons
        }

        static ButtonInfo TabButton(string text, string toolTip)
        {
            var b = new ButtonInfo { buttonText = text, n = text, method = () => { }, enabled = false, toolTip = toolTip };
            tabButtons.Add(b);
            return b;
        }

        void Update()
        {
            try
            {
                HandleTabButtons();
                RunBinds();
                UpdateNotifications();
            }
            catch (Exception e)
            {
                // Log each different error once instead of every frame.
                if (e.Message != lastError)
                {
                    lastError = e.Message;
                    log.LogError(e);
                }
            }
        }

        // Malachis flips a button's "enabled" when it's pressed; this reacts to those flips.
        static void HandleTabButtons()
        {
            bool changed = false;

            if (exitButton.enabled == true)
            {
                exitButton.enabled = false;
                inTab = false;
                WristMenu.pageNumber = 0;
                changed = true;
            }

            if (clearButton.enabled == true)
            {
                clearButton.enabled = false;
                foreach (string k in Keys)
                    binds[k] = null;
                StopBinding();
                Save();
                UpdateButtons();
                Notify("Cleared all keybinds.");
                changed = true;
            }

            // Only one bind button can be on at a time: turning one on turns the others off.
            string newlyOn = Keys.FirstOrDefault(k => k != bindingKey && bindButtons[k].enabled == true);
            if (newlyOn != null)
            {
                foreach (string k in Keys)
                    if (k != newlyOn)
                        bindButtons[k].enabled = false;
                bindingKey = newlyOn;
                Notify("Now press the mod you want on the " + KeyNames[newlyOn] + ".");
                changed = true;
            }
            else if (bindingKey != null && bindButtons[bindingKey].enabled != true)
            {
                Notify("Stopped binding to the " + KeyNames[bindingKey] + ".");
                bindingKey = null;
            }

            if (changed)
                RefreshMenu();
        }

        static void StopBinding()
        {
            if (bindingKey != null)
                bindButtons[bindingKey].enabled = false;
            bindingKey = null;
        }

        static void RunBinds()
        {
            var ci = ControllerInputPoller.instance;
            if (ci == null)
                return;

            bool changed = false;
            foreach (string k in Keys)
            {
                bool now = IsPressed(ci, k);
                bool was = lastPressed[k];
                lastPressed[k] = now;
                if (!now || was || binds[k] == null)
                    continue; // only act on the moment the button goes down

                ButtonInfo b = Find(binds[k]);
                if (b == null || !b.enabled.HasValue)
                    continue;
                b.enabled = !b.enabled.Value; // each press flips it
                Notify(b.buttonText + (b.enabled == true ? " <color=green>ON</color>" : " <color=red>OFF</color>"));
                // Malachis runs the mod's code (or its disable code) on its next frame.
                changed = true;
            }

            if (changed)
                RefreshMenu();
        }

        static bool IsPressed(ControllerInputPoller ci, string key)
        {
            switch (key)
            {
                case "A": return ci.rightControllerPrimaryButton;
                case "B": return ci.rightControllerSecondaryButton;
                case "X": return ci.leftControllerPrimaryButton;
                case "Y": return ci.leftControllerSecondaryButton;
                case "LG": return ci.leftGrab;
                case "RG": return ci.rightGrab;
                case "LT": return ci.leftControllerIndexFloat > 0.5f;
                case "RT": return ci.rightControllerIndexFloat > 0.5f;
                case "LJ": return WristMenu.LJoy();
                case "RJ": return WristMenu.RJoy();
                default: return false;
            }
        }

        // Called when a menu button is pressed. Returns true if the press was used to bind a mod,
        // in which case the menu shouldn't also turn the mod on.
        internal static bool TryBind(string pressed)
        {
            if (bindingKey == null)
                return false;
            if (pressed == "Next" || pressed == "Prev" || pressed == "sear" || pressed == "Dis" || pressed == "Home")
                return false;

            ButtonInfo b = Mods.LocalCB().FirstOrDefault(x => x.buttonText == pressed);
            if (b == null || !IsBindable(b))
                return false;

            string key = bindingKey;
            string keyName = KeyNames[key];
            string name = b.buttonText;

            if (binds[key] == name)
            {
                binds[key] = null;
                Notify("Unbound " + name + " from the " + keyName + ".");
            }
            else
            {
                // A mod lives on one button only: take it off any other button first.
                string other = Keys.FirstOrDefault(k => binds[k] == name);
                if (other != null)
                    binds[other] = null;

                string replaced = binds[key];
                binds[key] = name;
                Notify(replaced != null
                    ? "Replaced " + replaced + " with " + name + " on the " + keyName + "."
                    : "Bound " + name + " to the " + keyName + ".");
            }

            StopBinding(); // one mod per button, so binding is done
            Save();
            UpdateButtons();
            RefreshMenu();
            return true;
        }

        // Menu navigation (category buttons, Exit buttons, this tab's own buttons) can't be bound,
        // so you can still move around the menu while binding.
        static bool IsBindable(ButtonInfo b)
        {
            if (!b.enabled.HasValue)
                return false; // a label, not a button
            string t = b.buttonText;
            if (t.StartsWith("Exit") || t == "Keyboard" || t == "Search" || t == "Favorite Mods")
                return false;
            if (WristMenu.buttons.Contains(b) || tabButtons.Contains(b))
                return false;
            // Must be findable later by name (the Enabled Mods tab shows copies; this finds the real mod).
            return Find(t) != null;
        }

        // Looks a mod up by name in every category, settings included, but not search results.
        static ButtonInfo Find(string name)
        {
            return Mods.GetAllButtons(true, true, true).FirstOrDefault(x => x != null && x.buttonText == name);
        }

        // Each bind button shows what's on it, e.g. "A Button: Fly" or "A Button: none".
        static void UpdateButtons()
        {
            foreach (string k in Keys)
            {
                string mod = binds[k];
                var b = bindButtons[k];
                b.buttonText = KeyNames[k] + ": " + (mod ?? "none");
                b.n = b.buttonText;
                b.toolTip = mod == null
                    ? "Press, then press the mod you want on this button"
                    : "Press, then press another mod to replace " + mod + ", or " + mod + " again to unbind it";
            }
        }

        // Redraw only if the menu is open: Refresh would otherwise open it.
        static void RefreshMenu()
        {
            if (WristMenu.menu != null)
                WristMenu.Refresh();
        }

        // Shown on our own line of text instead of through Malachis' notifications: those share one list
        // that clears a line at a time on its own timer, so they can't promise 3 seconds.
        static void Notify(string message)
        {
            notifications.Add(new KeyValuePair<string, float>(
                "[<color=purple>KEYBINDS</color>] " + message, Time.time + NotifySeconds));
            if (notifications.Count > 5)
                notifications.RemoveAt(0); // keep at most 5 on screen
        }

        static void UpdateNotifications()
        {
            notifications.RemoveAll(n => Time.time >= n.Value);

            if (notifyText == null && !CreateNotifyText())
                return;

            string text = string.Join("\n", notifications.Select(n => n.Key));
            if (text != shownText)
            {
                shownText = text;
                notifyText.text = text;
            }
        }

        // Puts a text on Malachis' notification HUD (which follows your view), just above its own
        // notifications and styled the same. Returns false until that HUD exists.
        static bool CreateNotifyText()
        {
            if (NotifiLib.HUDObj == null || NotifiLib.Testtext == null)
                return false;
            Text theirs = NotifiLib.Testtext;
            var go = new GameObject("MalachisKeybinds_Notifications");
            go.transform.SetParent(NotifiLib.HUDObj.transform, false);
            notifyText = go.AddComponent<Text>();
            notifyText.font = theirs.font;
            notifyText.fontSize = theirs.fontSize;
            notifyText.material = theirs.material;
            notifyText.alignment = TextAnchor.LowerLeft;
            notifyText.supportRichText = true;
            notifyText.rectTransform.sizeDelta = theirs.rectTransform.sizeDelta;
            notifyText.rectTransform.localRotation = theirs.rectTransform.localRotation;
            notifyText.rectTransform.localScale = theirs.rectTransform.localScale;
            // Malachis' text box is 0.7 tall here; sit right on top of it.
            notifyText.rectTransform.localPosition = theirs.rectTransform.localPosition + new Vector3(0f, 0.75f, 0f);
            shownText = null;
            return true;
        }

        // File format: one line per bound button, "A;;Mod Name".
        static void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(SaveFile));
                var lines = new List<string>();
                foreach (string k in Keys)
                    if (binds[k] != null)
                        lines.Add(k + ";;" + binds[k]);
                File.WriteAllLines(SaveFile, lines);
            }
            catch (Exception e)
            {
                log.LogError("Couldn't save keybinds: " + e);
            }
        }

        static void Load()
        {
            try
            {
                if (!File.Exists(SaveFile))
                    return;
                foreach (string line in File.ReadAllLines(SaveFile))
                {
                    string[] parts = line.Split(new[] { ";;" }, StringSplitOptions.None);
                    if (binds.ContainsKey(parts[0])) // older files' HOLD line is ignored
                    {
                        // The 1.0 file could list several mods per button; keep the first.
                        string mod = parts.Skip(1).FirstOrDefault(p => p != "");
                        if (mod != null && !binds.Values.Contains(mod))
                            binds[parts[0]] = mod;
                    }
                }
            }
            catch (Exception e)
            {
                log.LogError("Couldn't load keybinds: " + e);
            }
        }
    }

    // Shows this tab's buttons while it's open.
    [HarmonyPatch(typeof(Mods), nameof(Mods.LocalCB))]
    static class LocalCBPatch
    {
        static void Postfix(ref List<ButtonInfo> __result)
        {
            if (Plugin.inTab && !Mods.searching)
                __result = Plugin.tabButtons;
        }
    }

    // While this tab is open the menu isn't on its main page (this also shows the Home button on later pages).
    [HarmonyPatch(typeof(Mods), nameof(Mods.InMain))]
    static class InMainPatch
    {
        static void Postfix(ref bool __result)
        {
            if (Plugin.inTab)
                __result = false;
        }
    }

    // Every menu button press goes through WristMenu.Toggle.
    [HarmonyPatch(typeof(WristMenu), nameof(WristMenu.Toggle))]
    static class TogglePatch
    {
        static bool Prefix(string r)
        {
            if (r == "Home")
            {
                Plugin.inTab = false; // Home leaves every tab
                return true;
            }
            return !Plugin.TryBind(r); // skip the normal toggle when the press bound a mod
        }
    }
}
