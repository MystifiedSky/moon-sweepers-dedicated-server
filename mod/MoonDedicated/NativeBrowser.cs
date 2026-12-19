using System;
using System.Collections.Generic;
using System.Linq;

namespace MoonDedicated
{
    // Server browser drawn with the game's own menu kit (MoonSimpleKit, TextMeshPro, uGUI),
    // laid out like the game's "Saved worlds" screen. All game access is late-bound (Ix):
    // if anything is missing, Open() returns false and InGameBrowser keeps its IMGUI fallback.
    // Data, queries and joining stay in InGameBrowser; this class only displays and forwards clicks.
    internal static class NativeBrowser
    {
        const string Kit = "MoonCleaners.MoonSimpleKit";
        const float X = 64, W = 1086, RowH = 85, RowPitch = 94, ListTop = 220, ListH = 500;
        const float ColPlayers = 560, ColGame = 700, ColStatus = 850;
        const int AlignLeft = 513, AlignRight = 516;

        static object menu, kit, screen, listView, list, content, details, status, passwordField, form, formTitle, nameField, addressField, prompt, promptText, group;
        static object joinChip, editChip, refreshChip, deleteChip, backChip, addChip, saveChip, cancelChip, cancelJoinChip, emptyText, connectChip, promptCancelChip;
        static float openedAt = -1;
        static object loader, loaderText, loaderBar;
        static readonly List<object> chips = new List<object>();
        static readonly Dictionary<object, bool> hovered = new Dictionary<object, bool>();
        static bool shownPrompt;
        static readonly List<object> rows = new List<object>();
        static readonly List<object> keep = new List<object>();   // il2cpp delegates must outlive the UI
        static IntPtr builtFor;
        static int shownVersion = -1, shownSelected = -2;
        static bool shownEditing, shownConfirm, hoverWarned;
        public static bool Active { get; private set; }
        public static string LastError { get; private set; } = "";

        static object White => Ix.Color(1, 1, 1);
        static object Grey => Ix.Color(0.62f, 0.62f, 0.70f);
        static object Orange => Ix.Color(0.96f, 0.49f, 0.13f);
        static object Green => Ix.Color(0.36f, 0.85f, 0.62f);

        public static bool Open()
        {
            try
            {
                var menuPtr = MenuButton.MenuPointer;
                if (menuPtr == IntPtr.Zero) throw new InvalidOperationException("main menu not available");
                if (builtFor != menuPtr || screen == null) Build(menuPtr);
                HideMenuChips(true);
                openedAt = UnityTime();
                Ix.Active(screen, true);
                Active = true; shownVersion = -1; shownSelected = -2;
                Sync();
                LastError = "";
                return true;
            }
            catch (Exception e)
            {
                LastError = e.Message;
                Log.Warn("Native server browser unavailable, using the fallback: " + e);
                try { if (screen != null) Ix.Active(screen, false); } catch { }
                screen = null; Active = false;
                return false;
            }
        }

        public static void Hide()
        {
            if (!Active) return;
            Active = false;
            try { Ix.Active(screen, false); HideMenuChips(false); Ix.Call(kit, "SidebarTo", 560f, false); openedAt = -1; }
            catch (Exception e) { Log.Warn("Native server browser hide: " + e.Message); }
        }

        // ------------------------------------------------------------------ building
        static object A(Action a) { var d = Ix.Action(() => { try { a(); } catch (Exception e) { InGameBrowser.Status = "Browser error: " + e.Message; Log.Error("native browser: " + e); } }); keep.Add(d); return d; }

        static object Text(object parent, string value, float x, float y, float w, float h, float size, object color, bool heavy, int align)
            => Ix.Call(kit, "Text", parent, value, x, y, w, h, size, color, heavy, align);

        static object Chip(object parent, string label, float x, float y, Action click, bool primary = false, float height = 60, float size = 26)
        {
            var chip = Ix.Call(kit, "NewChip", parent, label, x, y, height, size, A(click), null, null, primary);
            chips.Add(chip);
            Ix.Static(Kit, "Size", chip);          // computes the chip width from its label
            PlaceChip(chip, x, y);
            return chip;
        }
        static void HideMenuChips(bool hide)
        {
            foreach (var name in new[] { "discordChip", "reviewChip" })
            {
                try { var chip = Ix.Get(menu, name); if (chip != null) Show(chip, !hide); } catch { }
            }
        }

        // The kit sizes a chip's RectTransform from its label; its "width" field is not reliable.
        static float ChipWidth(object chip)
        {
            var rect = Ix.Get(chip, "rect");
            float w = Convert.ToSingle(Ix.Get(Ix.Get(rect, "sizeDelta"), "x"));
            if (w > 1) return w;
            var text = Ix.Get(chip, "text");
            float h = Convert.ToSingle(Ix.Get(chip, "height"));
            return text == null ? 160 : Convert.ToSingle(Ix.Get(text, "preferredWidth")) + h;
        }
        static void PlaceChip(object chip, float x, float y)
        {
            var rect = Ix.Get(chip, "rect");
            float h = Convert.ToSingle(Ix.Get(Ix.Get(rect, "sizeDelta"), "y"));
            if (h < 1) h = Convert.ToSingle(Ix.Get(chip, "height"));
            Ix.Static(Kit, "Place", rect, x, y, ChipWidth(chip), h);
        }
        static void Label(object chip, string label) { Ix.Static(Kit, "SetChip", chip, label); Ix.Static(Kit, "Size", chip); }
        static void Show(object chip, bool on) => Ix.Active(Ix.Get(chip, "rect"), on);

        static object Input(object parent, float x, float y, float w, float h, string placeholder, bool secret)
        {
            var box = Ix.Call(kit, "Rect", parent, secret ? "Password field" : "Text field", x, y, w, h);
            var image = Ix.AddComponent(Ix.GameObject(box), "UnityEngine.UI.Image");
            Ix.Set(image, "sprite", Ix.Static(Kit, "Rounded", false));
            Ix.Set(image, "type", 1);   // Sliced
            Ix.Set(image, "color", Ix.Color(0.07f, 0.07f, 0.10f, 0.95f));
            var view = Ix.Call(kit, "Rect", box, "Viewport", 18f, 0f, w - 36, h);
            Ix.AddComponent(Ix.GameObject(view), "UnityEngine.UI.RectMask2D");
            var text = Ix.Call(kit, "InputText", view, "", 24f, White, false);
            var hint = Ix.Call(kit, "InputText", view, placeholder, 24f, Grey, false);
            var field = Ix.AddComponent(Ix.GameObject(box), "TMPro.TMP_InputField");
            Ix.Set(field, "textViewport", view);
            Ix.Set(field, "textComponent", text);
            Ix.Set(field, "placeholder", hint);
            Ix.Set(field, "targetGraphic", image);
            Ix.Set(field, "richText", false);
            Ix.Set(field, "contentType", secret ? 7 : 0);     // Password / Standard
            Ix.Set(field, "lineType", 0);                     // SingleLine
            Ix.Set(field, "characterLimit", secret ? 128 : 260);
            Ix.Set(field, "customCaretColor", true);
            Ix.Set(field, "caretColor", Orange);
            Ix.Set(field, "caretWidth", 2);
            Ix.Set(field, "selectionColor", Ix.Color(0.96f, 0.49f, 0.13f, 0.35f));
            return field;
        }
        static string Value(object field) => (string)Ix.Get(field, "text") ?? "";
        static void Value(object field, string v) => Ix.Set(field, "text", v ?? "");

        static void Build(IntPtr menuPtr)
        {
            keep.Clear(); rows.Clear(); chips.Clear(); hovered.Clear();
            menu = Ix.Wrap("MoonCleaners.MoonMainMenu", menuPtr);
            kit = Ix.Get(menu, "kit");
            var frame = Ix.Get(menu, "frame");
            if (kit == null || frame == null) throw new InvalidOperationException("menu kit/frame missing");

            screen = Ix.Call(kit, "Rect", frame, "Dedicated servers", 0f, 0f, 1250f, 1080f);
            Ix.Call(kit, "Title", screen, "Dedicated servers", 54f);
            addChip = Chip(screen, "Add server", X + W - 220, 60, () => InGameBrowser.StartEdit(-1));
            PlaceChip(addChip, X + W - ChipWidth(addChip), 60);

            listView = Ix.Call(kit, "Rect", screen, "List view", 0f, 0f, 1250f, 1080f);
            Text(listView, "SERVER", X + 24, 172, 300, 36, 20, Grey, true, AlignLeft);
            Text(listView, "PLAYERS", X + ColPlayers, 172, 130, 36, 20, Grey, true, AlignLeft);
            Text(listView, "GAME", X + ColGame, 172, 130, 36, 20, Grey, true, AlignLeft);
            Text(listView, "STATUS", X + ColStatus, 172, 210, 36, 20, Grey, true, AlignRight);

            list = Ix.Call(kit, "ScrollingList", listView, "Server list", "Server content", X, ListTop, W, ListH + 80);
            content = Ix.Get(list, "content");
            emptyText = Text(listView, "No saved servers yet. Choose Add server and enter the address your host gave you (host:27026).", X + 24, ListTop + 20, W - 48, 80, 24, Grey, false, AlignLeft);
            details = Text(listView, "", X, ListTop + ListH + 100, W, 60, 22, Grey, false, AlignLeft);
            status = Text(screen, "", X, ListTop + ListH + 170, W, 60, 21, Grey, false, AlignLeft);

            float by = 980;
            joinChip = Chip(screen, "JOIN", X, by, () => InGameBrowser.JoinSelected(""), primary: true, height: 72, size: 30);
            float x = X + ChipWidth(joinChip) + 16;
            refreshChip = Chip(screen, "Refresh", x, by + 6, () => InGameBrowser.RefreshAll()); x += ChipWidth(refreshChip) + 16;
            editChip = Chip(screen, "Edit", x, by + 6, () => InGameBrowser.StartEdit(InGameBrowser.Selected)); x += ChipWidth(editChip) + 16;
            deleteChip = Chip(screen, "Delete", x, by + 6, () => InGameBrowser.DeleteSelected());
            try { Ix.Set(deleteChip, "destructive", true); Ix.Static(Kit, "Mark", deleteChip, false); } catch { }
            cancelJoinChip = Chip(screen, "Cancel join", x, by + 6, () => InGameBrowser.CancelJoin());
            backChip = Chip(screen, "BACK", X + W - 140, by + 6, () => InGameBrowser.Close());
            PlaceChip(backChip, X + W - ChipWidth(backChip), by + 6);

            // add / edit form, shown in place of the list
            form = Ix.Call(kit, "Rect", screen, "Server form", X, ListTop - 40, W, ListH + 40);
            formTitle = Text(form, "Add server", 0, 0, W, 50, 30, White, true, AlignLeft);
            Text(form, "Name", 0, 80, 300, 40, 24, Grey, true, AlignLeft);
            nameField = Input(form, 0, 125, W, 64, "Shown in your list, e.g. Friday crew", false);
            Text(form, "Address", 0, 220, 300, 40, 24, Grey, true, AlignLeft);
            addressField = Input(form, 0, 265, W, 64, "host:query-port, e.g. moon.example.com:27026", false);
            Text(form, "Ask the server host for the address. The query port is 27026 unless they changed it.", 0, 345, W, 40, 20, Grey, false, AlignLeft);
            saveChip = Chip(form, "Save", 0, 420, () => InGameBrowser.SaveEdit(Value(nameField), Value(addressField)), primary: true, height: 64, size: 28);
            cancelChip = Chip(form, "Cancel", ChipWidth(saveChip) + 16, 424, () => InGameBrowser.CancelEdit());
            Ix.Active(form, false);

            // password prompt, opened by JOIN when the server needs one
            prompt = Ix.Call(kit, "Rect", screen, "Password prompt", X, ListTop - 40, W, ListH + 40);
            Text(prompt, "Password required", 0, 0, W, 50, 30, White, true, AlignLeft);
            promptText = Text(prompt, "", 0, 70, W, 60, 24, Grey, false, AlignLeft);
            passwordField = Input(prompt, 0, 150, 640, 64, "Server password", true);
            connectChip = Chip(prompt, "Connect", 0, 250, () => InGameBrowser.JoinSelected(Value(passwordField)), primary: true, height: 64, size: 28);
            promptCancelChip = Chip(prompt, "Cancel", ChipWidth(connectChip) + 16, 254, () => InGameBrowser.CancelPassword());
            Ix.Active(prompt, false);
            // connection loader: indeterminate bar, removed again if the join fails
            loader = Ix.Call(kit, "Rect", screen, "Connecting", X, ListTop - 40, W, 300f);
            Text(loader, "Connecting", 0, 0, W, 50, 30, White, true, AlignLeft);
            loaderText = Text(loader, "", 0, 70, W, 60, 24, Grey, false, AlignLeft);
            Ix.Call(kit, "Line", loader, 0f, 160f, 640f, 10f, Ix.Color(1, 1, 1, 0.12f));
            loaderBar = Ix.Call(kit, "Line", loader, 0f, 160f, 160f, 10f, Orange);
            Ix.Active(loader, false);
            group = Ix.AddComponent(Ix.GameObject(screen), "UnityEngine.CanvasGroup");

            Ix.Active(screen, false);
            builtFor = menuPtr;
            Log.Info("native server browser built with the game's menu kit");
        }

        // ------------------------------------------------------------------ per-frame sync
        static float UnityTime() => Convert.ToSingle(Ix.Get(Ix.T("UnityEngine.Time"), "unscaledTime"));
        static void Animate()
        {
            if (openedAt < 0) return;
            float t = Math.Min(1f, (UnityTime() - openedAt) / 0.3f), e = 1 - (1 - t) * (1 - t) * (1 - t);   // ease-out cubic
            Ix.Call(kit, "SidebarTo", 560f + (1250f - 560f) * e, true);
            if (group != null) Ix.Set(group, "alpha", e);
            if (t >= 1) openedAt = -1;
        }

        // MoonWorkshopHover only records Over; the paused menu would draw the effect, so draw it here.
        static void Hover()
        {
            foreach (var chip in chips)
            {
                var hover = Ix.Get(chip, "hover");
                bool over = hover != null && (bool)Ix.Get(hover, "Over") && (bool)Ix.Get(Ix.GameObject(Ix.Get(chip, "rect")), "activeInHierarchy");
                if (hovered.TryGetValue(chip, out var was) && was == over) continue;
                hovered[chip] = over;
                float k = over ? 1.06f : 1f;
                Ix.Set(Ix.Get(chip, "rect"), "localScale", Ix.Vec3(k, k, 1));
                if (!(bool)Ix.Get(chip, "primary") && !(bool)Ix.Get(chip, "destructive")) Ix.Static(Kit, "Mark", chip, over);
            }
            int sel = InGameBrowser.Selected;
            for (int i = 0; i < rows.Count; i++)
            {
                var choice = ((Row)rows[i]).choice;
                var hover = Ix.Get(choice, "hover");
                bool over = hover != null && (bool)Ix.Get(hover, "Over");
                var own = ((Row)rows[i]).hover;
                over |= own != null && (bool)Ix.Get(own, "Over");
                bool lit = over || i == sel;
                if (hovered.TryGetValue(choice, out var was) && was == lit) continue;
                hovered[choice] = lit;
                Ix.Static(Kit, "Mark", choice, lit);
            }
        }
        public static void Sync()
        {
            if (!Active) return;
            Animate();
            try { Hover(); } catch (Exception e) { if (!hoverWarned) { hoverWarned = true; Log.Warn("native browser hover: " + e.Message); } }
            var servers = InGameBrowser.Servers;
            if (shownVersion != InGameBrowser.Version) { Rebuild(servers); shownVersion = InGameBrowser.Version; shownSelected = -2; }

            bool editing = InGameBrowser.Editing;
            if (editing != shownEditing)
            {
                shownEditing = editing;
                Ix.Active(form, editing);
                if (editing)
                {
                    var e = InGameBrowser.EditEntry;
                    Ix.Set(formTitle, "text", InGameBrowser.EditIndex < 0 ? "Add server" : "Edit server");
                    Value(nameField, e?.name); Value(addressField, e?.address);
                }
            }
            bool prompting = InGameBrowser.PasswordPrompt && !editing;
            if (prompting != shownPrompt)
            {
                shownPrompt = prompting; Ix.Active(prompt, prompting); Value(passwordField, "");
                if (prompting) { Ix.Set(promptText, "text", InGameBrowser.PromptServer + " asks for a password. Ask the server host for it."); try { Ix.Call(passwordField, "ActivateInputField"); } catch { } }
            }
            bool connectingView = InGameBrowser.Connecting;
            Ix.Active(loader, connectingView);
            if (connectingView)
            {
                Ix.Set(loaderText, "text", (InGameBrowser.Status ?? "").Length > 0 ? InGameBrowser.Status : "Connecting to " + InGameBrowser.ConnectingTo + "...");
                float t = UnityTime();
                float x = (640f - 160f) * (0.5f + 0.5f * (float)Math.Sin(t * 3.2f));
                Ix.Static(Kit, "Place", Ix.Get(loaderBar, "rectTransform"), x, 160f, 160f, 10f);
            }
            Ix.Active(listView, !editing && !prompting && !connectingView);
            Ix.Active(emptyText, servers.Count == 0);

            int sel = InGameBrowser.Selected;
            if (sel != shownSelected) { foreach (var r in rows) hovered.Remove(((Row)r).choice); shownSelected = sel; }
            for (int i = 0; i < rows.Count && i < servers.Count; i++) UpdateRow(rows[i], servers[i]);

            bool has = sel >= 0 && sel < servers.Count && !editing && !prompting;
            bool connecting = InGameBrowser.Connecting;
            foreach (var c in new[] { editChip, deleteChip }) Show(c, has && !connecting);
            Show(joinChip, has && !connecting);
            Show(cancelJoinChip, connecting);
            Show(refreshChip, !editing && !prompting && servers.Count > 0 && !connecting);
            Show(addChip, !editing && !prompting);
            bool confirming = InGameBrowser.ConfirmingDelete;
            if (confirming != shownConfirm) { shownConfirm = confirming; Label(deleteChip, confirming ? "Confirm delete" : "Delete"); }

            string detail = "";
            if (has && InGameBrowser.Results.TryGetValue(servers[sel].address, out var q))
            {
                string mods = q.Rules.GetValueOrDefault("moon_mods", "");
                detail = q.Name + "   ·   " + (q.Password ? "password required" : "no password") + "   ·   mods: " + (mods.Length == 0 ? "none required" : mods);
                if (q.Rules.TryGetValue("moon_motd", out var motd) && motd.Length > 0) detail += "\n" + motd;
            }
            Ix.Set(details, "text", detail);
            Ix.Set(status, "text", connectingView ? "" : InGameBrowser.Status ?? "");
        }

        static object TryHover(object graphic)
        {
            try { return Ix.AddComponent(Ix.GameObject(graphic), "MoonCleaners.MoonWorkshopHover"); } catch { return null; }
        }
        static void Rebuild(List<InGameBrowser.Entry> servers)
        {
            foreach (var r in rows) hovered.Remove(((Row)r).choice);
            foreach (var r in rows) Ix.Destroy(Ix.Get(Ix.Get(r, "choice"), "rect"));
            rows.Clear();
            for (int i = 0; i < servers.Count; i++)
            {
                int index = i;
                var choice = Ix.Call(kit, "NewRow", content, "Server row", servers[i].name, i * RowPitch, RowH, 0f, A(() => InGameBrowser.Select(index)), 27f, true);
                var rect = Ix.Get(choice, "rect");
                // the kit row has no raycast target of its own here: add a transparent, clickable cover
                var hit = Ix.Call(kit, "Line", rect, 0f, 0f, W, RowH, Ix.Color(0, 0, 0, 0.004f));
                Ix.Set(hit, "raycastTarget", true);
                Ix.Static(Kit, "OnClick", hit, A(() => InGameBrowser.Select(index)));
                var row = new Row
                {
                    choice = choice,
                    players = Text(rect, "", ColPlayers, 0, 130, RowH, 24, White, true, AlignLeft),
                    game = Text(rect, "", ColGame, 0, 140, RowH, 24, White, true, AlignLeft),
                    state = Text(rect, "", ColStatus, 0, 210, RowH, 22, Grey, true, AlignRight),
                    hit = hit,
                    hover = TryHover(hit),
                };
                rows.Add(row);
            }
            var contentRect = content;
            Ix.Set(contentRect, "sizeDelta", Ix.Vec2(Convert.ToSingle(Ix.Get(Ix.Get(contentRect, "sizeDelta"), "x")), Math.Max(ListH, servers.Count * RowPitch)));
        }

        sealed class Row { public object choice, players, game, state, hit, hover; }
        static void UpdateRow(object o, InGameBrowser.Entry e)
        {
            var r = (Row)o;
            var choice = r.choice;
            Ix.Set(Ix.Get(choice, "title"), "text", e.name);
            var detail = Ix.Get(choice, "detail");
            if (detail != null) Ix.Set(detail, "text", e.address);
            if (InGameBrowser.Results.TryGetValue(e.address, out var q))
            {
                Ix.Set(r.players, "text", q.Players + "/" + q.Capacity);
                Ix.Set(r.game, "text", "v" + q.Version);
                bool ok = q.Version == Cfg.GameVersion;
                Ix.Set(r.state, "text", !ok ? "Other version" : q.Players >= q.Capacity ? "Full" : q.Password ? "Online · password" : "Online");
                Ix.Set(r.state, "color", ok && q.Players < q.Capacity ? Green : Orange);
            }
            else
            {
                Ix.Set(r.players, "text", "–"); Ix.Set(r.game, "text", "–");
                Ix.Set(r.state, "text", InGameBrowser.QueryError(e.address) ?? (InGameBrowser.Querying(e.address) ? "Checking…" : "Not checked"));
                Ix.Set(r.state, "color", Grey);
            }
        }
    }
}
