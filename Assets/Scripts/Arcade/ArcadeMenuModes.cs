using System.Collections.Generic;
using PokretArena.UI;
using UnityEngine;
using UnityEngine.UI;

namespace PokretArena.Arcade
{
    /// <summary>
    /// The menu pages for the ways to play and the players: the modes, the player bar on the game page, the
    /// profiles, the character creator with its 3D preview, the tournament with its bracket, the party and the
    /// daily challenges. All work with the hand cursor (hold on a button, or close the hand) and by touch.
    /// </summary>
    public sealed partial class ArcadeMenu
    {
        static readonly Color Soft = new Color(0.25f, 0.42f, 0.38f);
        static readonly Color Cell = new Color(0.9f, 0.97f, 0.94f, 0.95f);

        static Text PageTitle(RectTransform page, string text)
        {
            var title = Look.Text(page, text, 76, Look.Teal);
            UiKit.Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -110f), new Vector2(1300f, 90f));
            title.gameObject.AddComponent<Outline>().effectColor = new Color(1f, 1f, 1f, 0.9f);
            return title;
        }

        static void Clear(Transform parent)
        {
            for (int i = parent.childCount - 1; i >= 0; i--) Destroy(parent.GetChild(i).gameObject);
        }

        static RectTransform Area(Transform parent, string name)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            UiKit.Fill(rect);
            return rect;
        }

        static Image Tile(Transform parent, string name, Vector2 position, Vector2 size, Color color, UnityEngine.Events.UnityAction action = null)
        {
            var tile = Look.Image(parent, name, Look.Round, color, true);
            Look.Radius(tile, 24f);
            UiKit.Place(tile.rectTransform, new Vector2(0f, 1f), position, size);
            if (action != null)
            {
                tile.raycastTarget = true;
                tile.gameObject.AddComponent<Button>().onClick.AddListener(action);
            }
            return tile;
        }

        static Text Line(Transform parent, string text, int size, Color color, Vector2 position, Vector2 box, TextAnchor anchor = TextAnchor.MiddleLeft, bool heavy = true)
        {
            var line = Look.Text(parent, text, size, color, anchor, heavy);
            UiKit.Place(line.rectTransform, new Vector2(0f, 1f), position, box);
            line.supportRichText = true;
            return line;
        }

        // ---------- Modes ----------

        void BuildModes(RectTransform page)
        {
            PageTitle(page, "KAKO IGRAMO?");
            Back(page);
            var modes = Session.Modes;
            const float width = 400f, height = 230f, gap = 26f;
            for (int i = 0; i < modes.Length; i++)
            {
                var (mode, name, line, icon) = modes[i];
                int row = i < 4 ? 0 : 1, inRow = row == 0 ? 4 : 3, column = row == 0 ? i : i - 4;
                float x = (column - (inRow - 1) * 0.5f) * (width + gap);
                float y = row == 0 ? 60f : -230f;
                var card = GlassButton(page, name, () => ChooseMode(mode), new Vector2(0.5f, 0.5f), new Vector2(x, y), new Vector2(width, height), 32f, 0.88f);
                var badge = Look.Image(card.transform, "Badge", UiKit.Circle, i % 2 == 0 ? Look.Orange : Look.TealBright);
                UiKit.Place(badge.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -24f), new Vector2(84f, 84f));
                var mark = Look.Image(badge.transform, "Icon", Look.Icon(icon), Color.white);
                UiKit.Fill(mark.rectTransform, 16f);
                var title = Look.Text(card.transform, name, 34, Look.Ink);
                UiKit.Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -124f), new Vector2(width - 20f, 46f));
                var small = Look.Text(card.transform, line, 22, Soft, TextAnchor.UpperCenter, false);
                UiKit.Place(small.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -170f), new Vector2(width - 40f, 60f));
            }
        }

        void ChooseMode(Session.Mode mode)
        {
            Session.SetMode(mode);
            switch (mode)
            {
                case Session.Mode.Tournament: Show(Page.Tournament); break;
                case Session.Mode.Party: Show(Page.Party); break;
                case Session.Mode.Challenge: Show(Page.Challenges); break;
                default: Show(Page.Games); break;
            }
        }

        // ---------- The player bar on the game page ----------

        Button _oneButton, _twoButton, _p1Button, _p2Button, _paceButton;
        Text _gamesTitle;

        void BuildPlayerBar(RectTransform page)
        {
            _oneButton = Look.Pill(page, "1 IGRAČ", Color.white, () => { Session.Players = 1; RefreshPlayerBar(); }, 26, Look.Icon("person"));
            Look.PlacePill(_oneButton, new Vector2(0.5f, 0f), new Vector2(-720f, 40f), new Vector2(230f, 76f));
            _twoButton = Look.Pill(page, "2 IGRAČA", Color.white, () => { Session.Players = 2; RefreshPlayerBar(); }, 26, Look.Icon("people"));
            Look.PlacePill(_twoButton, new Vector2(0.5f, 0f), new Vector2(-480f, 40f), new Vector2(230f, 76f));
            _p1Button = Look.Pill(page, "IGRAČ 1", Color.white, () => { Profiles.NextFor(0); RefreshPlayerBar(); }, 24);
            Look.PlacePill(_p1Button, new Vector2(0.5f, 0f), new Vector2(-170f, 40f), new Vector2(330f, 76f));
            _p2Button = Look.Pill(page, "IGRAČ 2", Color.white, () => { Profiles.NextFor(1); RefreshPlayerBar(); }, 24);
            Look.PlacePill(_p2Button, new Vector2(0.5f, 0f), new Vector2(180f, 40f), new Vector2(330f, 76f));
            _paceButton = Look.Pill(page, "TEŽINA", Color.white, () => { Prefs.Difficulty = (Prefs.Difficulty + 1) % 3; RefreshPlayerBar(); }, 24, Look.Icon("level"));
            Look.PlacePill(_paceButton, new Vector2(0.5f, 0f), new Vector2(510f, 40f), new Vector2(290f, 76f));
        }

        void RefreshPlayerBar()
        {
            if (_oneButton == null) return;
            bool two = Session.Players > 1 || Session.NeedsTwo;
            Tint(_oneButton, !two);
            Tint(_twoButton, two);
            _oneButton.interactable = !Session.NeedsTwo;
            UiKit.SetText(_p1Button, $"1: {Profiles.Active(0).name}  ▸");
            UiKit.SetText(_p2Button, $"2: {Profiles.Active(1).name}  ▸");
            ((RectTransform)_p2Button.transform.parent).gameObject.SetActive(two);
            UiKit.SetText(_paceButton, Prefs.DifficultyName(Prefs.Difficulty));
            if (_gamesTitle != null) _gamesTitle.text = Session.Current == Session.Mode.Free ? "ODABERI IGRU" : $"{Session.ModeName}: ODABERI IGRU";
            FillCarousel();
        }

        /// <summary>Colours a pill as chosen (teal, white text) or not (white).</summary>
        static void Tint(Button pill, bool on)
        {
            var face = pill.transform.Find("Face");
            if (face != null) face.GetComponent<Image>().color = on ? Look.Teal : Color.white;
            var rim = pill.transform.Find("Rim");
            if (rim != null) rim.GetComponent<Image>().color = on ? Color.Lerp(Look.Teal, Color.black, 0.22f) : new Color(0.78f, 0.78f, 0.78f);
            pill.GetComponent<Image>().color = on ? Look.Teal : Color.white;
            foreach (var text in pill.GetComponentsInChildren<Text>()) text.color = on ? Color.white : Look.Ink;
            var icon = pill.transform.Find("Icon");
            if (icon != null) icon.GetComponent<Image>().color = on ? Color.white : Look.Ink;
        }

        // ---------- Profiles ----------

        int _selected;
        RectTransform _profileList, _profileDetail;

        void BuildProfiles(RectTransform page)
        {
            PageTitle(page, "PROFILI");
            Back(page);
            var panel = Look.Glass(page, "Profiles", 36f, 0.86f);
            var area = Look.PlaceGlass(panel, new Vector2(0.5f, 0.5f), new Vector2(0f, -70f), new Vector2(1700f, 760f));
            _profileList = Area(area, "List");
            _profileDetail = Area(area, "Detail");
        }

        void RefreshProfiles()
        {
            if (_profileList == null) return;
            Clear(_profileList);
            Clear(_profileDetail);
            _selected = Mathf.Clamp(_selected, 0, Profiles.Count - 1);
            // Up to eight tiles on the left, two columns.
            for (int i = 0; i < Profiles.Max; i++)
            {
                int index = i;
                Vector2 at = new Vector2(30f + (i % 2) * 300f, -30f - (i / 2) * 120f);
                if (i >= Profiles.Count)
                {
                    if (i == Profiles.Count)
                    {
                        var add = Tile(_profileList, "Add", at, new Vector2(280f, 104f), new Color(1f, 1f, 1f, 0.6f), () => { _selected = Profiles.Create(); ArcadeSfx.Play(ArcadeSfx.Pop); RefreshProfiles(); });
                        Line(add.transform, "+ NOVI PROFIL", 26, Look.Teal, new Vector2(0f, 0f), new Vector2(280f, 104f), TextAnchor.MiddleCenter);
                    }
                    continue;
                }
                var profile = Profiles.All[i];
                bool chosen = i == _selected;
                var tile = Tile(_profileList, profile.name, at, new Vector2(280f, 104f), chosen ? Look.Teal : Cell, () => { _selected = index; RefreshProfiles(); });
                var dot = Look.Image(tile.transform, "Colour", UiKit.Circle, CharacterStyle.Cloth[profile.shirt].color);
                UiKit.Place(dot.rectTransform, new Vector2(0f, 0.5f), new Vector2(16f, 0f), new Vector2(58f, 58f));
                var face = Look.Image(dot.transform, "Icon", Look.Icon("person"), Color.white);
                UiKit.Fill(face.rectTransform, 10f);
                Line(tile.transform, profile.name, 28, chosen ? Color.white : Look.Ink, new Vector2(88f, -14f), new Vector2(190f, 40f));
                string who = Profiles.ActiveIndex(0) == i ? " · IGRAČ 1" : Profiles.ActiveIndex(1) == i ? " · IGRAČ 2" : "";
                Line(tile.transform, $"Razina {profile.Level}{who}", 20, chosen ? new Color(0.85f, 1f, 0.95f) : Soft, new Vector2(88f, -56f), new Vector2(190f, 34f), TextAnchor.MiddleLeft, false);
            }

            var p = Profiles.All[_selected];
            var (have, need) = Profiles.LevelProgress(p.stars);
            const float left = 660f;
            Line(_profileDetail, p.name, 66, Look.Ink, new Vector2(left, -24f), new Vector2(560f, 80f));
            var star = Look.Image(_profileDetail, "Star", Look.Icon("star"), Look.Yellow);
            UiKit.Place(star.rectTransform, new Vector2(0f, 1f), new Vector2(left, -112f), new Vector2(46f, 46f));
            Line(_profileDetail, $"Razina {p.Level}   ·   {p.stars} ★   ·   do iduće razine {need - have} ★", 28, Look.Orange, new Vector2(left + 58f, -110f), new Vector2(900f, 50f));
            Line(_profileDetail, $"Odigrano rundi: {p.rounds}   ·   pobjeda u dvoje: {p.wins}", 24, Soft, new Vector2(left, -164f), new Vector2(900f, 40f), TextAnchor.MiddleLeft, false);

            int index0 = _selected;
            var rename = Look.Pill(_profileDetail, "DRUGO IME ▸", Color.white, () => { Profiles.NextName(index0); RefreshProfiles(); }, 24);
            Look.PlacePill(rename, new Vector2(0f, 1f), new Vector2(left, -220f), new Vector2(250f, 74f));
            var type = Look.Pill(_profileDetail, "UPIŠI IME", Color.white, () => TypeName(index0), 24);
            Look.PlacePill(type, new Vector2(0f, 1f), new Vector2(left + 260f, -220f), new Vector2(220f, 74f));
            var edit = Look.Pill(_profileDetail, "UREDI LIK", Look.TealBright, () => { _editing = index0; Show(Page.Creator); }, 24, Look.Icon("person"));
            Look.PlacePill(edit, new Vector2(0f, 1f), new Vector2(left + 490f, -220f), new Vector2(260f, 74f));
            var remove = Look.Pill(_profileDetail, "OBRIŠI", Color.white, () => { Profiles.Remove(index0); _selected = 0; RefreshProfiles(); }, 22, Look.Icon("close"));
            Look.PlacePill(remove, new Vector2(0f, 1f), new Vector2(left + 760f, -220f), new Vector2(200f, 74f));
            remove.gameObject.AddComponent<SlowPress>();
            remove.interactable = Profiles.Count > 2;
            var as1 = Look.Pill(_profileDetail, "IGRA KAO IGRAČ 1", Color.white, () => { Profiles.SetActive(0, index0); if (Profiles.ActiveIndex(1) == index0) Profiles.NextFor(1); RefreshProfiles(); }, 22);
            Look.PlacePill(as1, new Vector2(0f, 1f), new Vector2(left, -306f), new Vector2(330f, 70f));
            var as2 = Look.Pill(_profileDetail, "IGRA KAO IGRAČ 2", Color.white, () => { Profiles.SetActive(1, index0); if (Profiles.ActiveIndex(0) == index0) Profiles.NextFor(0); RefreshProfiles(); }, 22);
            Look.PlacePill(as2, new Vector2(0f, 1f), new Vector2(left + 340f, -306f), new Vector2(330f, 70f));

            // Records per game: free play and against the clock.
            Line(_profileDetail, "REKORDI", 32, Look.Teal, new Vector2(left, -394f), new Vector2(400f, 46f));
            var games = GameCatalog.Games;
            for (int i = 0; i < games.Length && i < 12; i++)
            {
                int column = i % 3, row = i / 3;
                var cell = Tile(_profileDetail, games[i].title, new Vector2(left + column * 330f, -448f - row * 70f), new Vector2(316f, 60f), Cell);
                Line(cell.transform, games[i].title, 20, Look.Ink, new Vector2(14f, 0f), new Vector2(180f, 60f));
                int free = p.Best($"{games[i].scene}.{Session.Mode.Free}"), clock = p.Best($"{games[i].scene}.{Session.Mode.TimeAttack}");
                Line(cell.transform, $"{(free > 0 ? free.ToString() : "–")} <size=16>· {(clock > 0 ? clock.ToString() : "–")}</size>", 24, Look.Orange, new Vector2(190f, 0f), new Vector2(116f, 60f), TextAnchor.MiddleRight);
            }
            Line(_profileDetail, "(slobodna igra · utrka s vremenom)", 18, Soft, new Vector2(left + 170f, -394f), new Vector2(500f, 46f), TextAnchor.MiddleLeft, false);
        }

        /// <summary>A name typed with the phone's keyboard (by touch; with the hand use "DRUGO IME").</summary>
        void TypeName(int index)
        {
            var holder = Look.Glass(_canvas, "Type Name", 30f, 0.96f);
            var box = Look.PlaceGlass(holder, new Vector2(0.5f, 0.5f), new Vector2(0f, 60f), new Vector2(800f, 300f));
            var root = holder.transform.parent.gameObject;
            Line(box, "Upiši ime (dodirni polje):", 30, Look.Ink, new Vector2(40f, -30f), new Vector2(720f, 50f));
            var fieldImage = Look.Image(box, "Field", Look.Round, Color.white, true);
            Look.Radius(fieldImage, 20f);
            fieldImage.raycastTarget = true;
            UiKit.Place(fieldImage.rectTransform, new Vector2(0f, 1f), new Vector2(40f, -96f), new Vector2(720f, 80f));
            var text = Look.Text(fieldImage.transform, "", 40, Look.Ink, TextAnchor.MiddleLeft);
            UiKit.Fill(text.rectTransform, 16f);
            text.supportRichText = false;
            var field = fieldImage.gameObject.AddComponent<InputField>();
            field.textComponent = text;
            field.characterLimit = 12;
            field.text = Profiles.All[index].name;
            var ok = Look.Pill(box, "SPREMI", Look.Green, () => { Profiles.Rename(index, field.text); Destroy(root); RefreshProfiles(); }, 30, Look.Icon("check"));
            Look.PlacePill(ok, new Vector2(0.5f, 0f), new Vector2(-150f, 20f), new Vector2(260f, 84f));
            var cancel = Look.Pill(box, "ODUSTANI", Color.white, () => Destroy(root), 26);
            Look.PlacePill(cancel, new Vector2(0.5f, 0f), new Vector2(150f, 20f), new Vector2(260f, 84f));
            field.ActivateInputField();
        }

        // ---------- Character creator ----------

        int _editing;
        RectTransform _creatorRows;
        Text _creatorName, _creatorHint;
        GameObject _previewMale, _previewFemale, _menuPeople;
        float _previewTurn;

        void BuildCreator(RectTransform page)
        {
            PageTitle(page, "MOJ LIK");
            var back = Look.Pill(page, "NATRAG", Color.white, () => Show(Page.Profile), 30, Look.Icon("back"));
            Look.PlacePill(back, new Vector2(0f, 1f), new Vector2(40f, -130f), new Vector2(260f, 86f));
            var panel = Look.Glass(page, "Creator", 36f, 0.88f);
            var area = Look.PlaceGlass(panel, new Vector2(1f, 0.5f), new Vector2(-60f, -60f), new Vector2(980f, 800f));
            ((RectTransform)panel.transform.parent).pivot = new Vector2(1f, 0.5f);
            _creatorName = Line(area, "", 46, Look.Ink, new Vector2(40f, -26f), new Vector2(600f, 64f));
            var next = Look.Pill(area, "DRUGI PROFIL ▸", Color.white, () => { _editing = (_editing + 1) % Profiles.Count; RefreshCreator(); }, 22);
            Look.PlacePill(next, new Vector2(1f, 1f), new Vector2(-30f, -30f), new Vector2(270f, 70f));
            ((RectTransform)next.transform.parent).pivot = new Vector2(1f, 1f);
            _creatorRows = Area(area, "Rows");
            _creatorHint = Line(area, "", 22, Soft, new Vector2(40f, -690f), new Vector2(900f, 70f), TextAnchor.UpperLeft, false);

            // The two preview bodies built into the menu scene, far to the side until this page opens.
            _previewMale = GameObject.Find("Player Character");
            _previewFemale = GameObject.Find("Player Character Alt");
            _menuPeople = GameObject.Find("Menu People");
            ShowPreview(false);
        }

        /// <summary>The rows of the creator: name, the value, and arrows that skip what is not open yet.</summary>
        void RefreshCreator()
        {
            if (_creatorRows == null) return;
            _editing = Mathf.Clamp(_editing, 0, Profiles.Count - 1);
            var p = Profiles.All[_editing];
            _creatorName.text = $"{p.name}  <size=26><color=#{ColorUtility.ToHtmlStringRGB(Look.Orange)}>razina {p.Level}</color></size>";
            Clear(_creatorRows);
            var rows = new (string name, int count, System.Func<int> get, System.Action<int> set, System.Func<int, string> label, System.Func<int, int> level)[]
            {
                ("TIJELO", 2, () => p.female ? 1 : 0, v => p.female = v == 1, v => v == 1 ? "ŽENSKO" : "MUŠKO", v => 1),
                ("KOŽA", CharacterStyle.Skins.Length, () => p.skin, v => p.skin = v, v => CharacterStyle.Skins[v].name, v => CharacterStyle.Skins[v].level),
                ("KOSA", CharacterStyle.Hairs.Length, () => p.hair, v => p.hair = v, v => CharacterStyle.Hairs[v].name, v => CharacterStyle.Hairs[v].level),
                ("BOJA KOSE", CharacterStyle.HairColors.Length, () => p.hairColor, v => p.hairColor = v, v => CharacterStyle.HairColors[v].name, v => CharacterStyle.HairColors[v].level),
                ("MAJICA", CharacterStyle.Cloth.Length, () => p.shirt, v => p.shirt = v, v => CharacterStyle.Cloth[v].name, v => CharacterStyle.Cloth[v].level),
                ("HLAČICE", CharacterStyle.Cloth.Length, () => p.shorts, v => p.shorts = v, v => CharacterStyle.Cloth[v].name, v => CharacterStyle.Cloth[v].level),
                ("TENISICE", CharacterStyle.Shoes.Length, () => p.shoes, v => p.shoes = v, v => CharacterStyle.Shoes[v].name, v => CharacterStyle.Shoes[v].level),
                ("OPREMA", CharacterStyle.Gear.Length, () => p.gear, v => p.gear = v, v => CharacterStyle.Gear[v].name, v => CharacterStyle.Gear[v].level),
            };
            var locked = new List<string>();
            for (int r = 0; r < rows.Length; r++)
            {
                var row = rows[r];
                float y = -110f - r * 72f;
                Line(_creatorRows, row.name, 26, Soft, new Vector2(40f, y), new Vector2(220f, 60f));
                Color swatch = row.name == "MAJICA" || row.name == "HLAČICE" ? CharacterStyle.Cloth[row.get()].color
                    : row.name == "TENISICE" ? CharacterStyle.Shoes[row.get()].color
                    : row.name == "KOŽA" ? CharacterStyle.Skins[row.get()].color * 0.85f
                    : row.name == "BOJA KOSE" ? CharacterStyle.HairColors[row.get()].color : Color.clear;
                if (swatch.a > 0f)
                {
                    var dot = Look.Image(_creatorRows, "Swatch", UiKit.Circle, swatch);
                    UiKit.Place(dot.rectTransform, new Vector2(0f, 1f), new Vector2(700f, y - 12f), new Vector2(36f, 36f));
                }
                Line(_creatorRows, row.label(row.get()), 28, Look.Ink, new Vector2(350f, y), new Vector2(340f, 60f), TextAnchor.MiddleCenter);
                foreach (int step in new[] { -1, 1 })
                {
                    var arrow = Look.Pill(_creatorRows, "", Color.white, () =>
                    {
                        int value = row.get();
                        for (int k = 0; k < row.count; k++)
                        {
                            value = (value + step + row.count) % row.count;
                            if (CharacterStyle.Open(row.level(value), p)) break;
                        }
                        row.set(value);
                        Profiles.Save();
                        ArcadeSfx.Play(ArcadeSfx.Pop, 0.5f, 1.2f);
                        RefreshCreator();
                    }, 10);
                    Look.PlacePill(arrow, new Vector2(0f, 1f), new Vector2(step < 0 ? 240f : 740f, y + 8f), new Vector2(84f, 76f));
                    var mark = Look.Image(arrow.transform, "Icon", Look.Icon(step < 0 ? "left" : "right"), Look.Teal);
                    UiKit.Place(mark.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 3f), new Vector2(40f, 40f));
                }
                for (int v = 0; v < row.count; v++)
                    if (!CharacterStyle.Open(row.level(v), p)) locked.Add($"{row.label(v).ToLowerInvariant()} ({row.level(v)})");
            }
            _creatorHint.text = locked.Count == 0 ? "Sve je otključano. Bravo!"
                : $"Zaključano dok ne skupiš zvjezdice (razina u zagradi): {string.Join(", ", locked.GetRange(0, Mathf.Min(8, locked.Count)))}{(locked.Count > 8 ? "…" : "")}";
            DressPreview();
        }

        void ShowPreview(bool show)
        {
            if (_menuPeople != null) _menuPeople.SetActive(!show);
            if (!show)
            {
                if (_previewMale != null) _previewMale.SetActive(false);
                if (_previewFemale != null) _previewFemale.SetActive(false);
            }
        }

        void DressPreview()
        {
            var p = Profiles.All[_editing];
            var body = p.female ? _previewFemale : _previewMale;
            var other = p.female ? _previewMale : _previewFemale;
            if (other != null) other.SetActive(false);
            if (body == null) return;
            body.SetActive(true);
            // On the left of the screen, close enough to see the face, in front of the beach.
            body.transform.position = new Vector3(-1.35f, 0f, -1.2f);
            CharacterStyle.Apply(body, p);
        }

        void UpdatePreview()
        {
            if (_page != Page.Creator) return;
            _previewTurn += Time.unscaledDeltaTime;
            // Facing the camera, turning a little to each side to show the clothes.
            var view = Camera.main;
            foreach (var body in new[] { _previewMale, _previewFemale })
                if (body != null && body.activeSelf)
                {
                    Vector3 toCamera = view != null ? view.transform.position - body.transform.position : Vector3.back;
                    toCamera.y = 0f;
                    // The animations look towards -z.
                    body.transform.rotation = Quaternion.LookRotation(-toCamera) * Quaternion.Euler(0f, Mathf.Sin(_previewTurn * 0.6f) * 35f, 0f);
                }
        }

        // ---------- Party ----------

        int _partyGames = 3;
        Button[] _partyCounts;
        Text _partyText;

        void BuildParty(RectTransform page)
        {
            PageTitle(page, "PARTY");
            var back = Look.Pill(page, "NATRAG", Color.white, () => Show(Page.Modes), 30, Look.Icon("back"));
            Look.PlacePill(back, new Vector2(0f, 1f), new Vector2(40f, -130f), new Vector2(260f, 86f));
            var panel = Look.Glass(page, "Party", 36f, 0.88f);
            var area = Look.PlaceGlass(panel, new Vector2(0.5f, 0.5f), new Vector2(0f, -60f), new Vector2(1200f, 640f));
            Line(area, "Igre se biraju nasumce, jedna za drugom. Za dvoje: tko dobije više igara, pobjeđuje.", 28, Look.Ink, new Vector2(50f, -40f), new Vector2(1100f, 80f), TextAnchor.UpperLeft, false);
            Line(area, "KOLIKO IGARA?", 32, Look.Teal, new Vector2(50f, -130f), new Vector2(600f, 50f));
            int[] counts = { 3, 5, 7 };
            _partyCounts = new Button[counts.Length];
            for (int i = 0; i < counts.Length; i++)
            {
                int n = counts[i];
                _partyCounts[i] = Look.Pill(area, n.ToString(), Color.white, () => { _partyGames = n; RefreshParty(); }, 40);
                Look.PlacePill(_partyCounts[i], new Vector2(0f, 1f), new Vector2(50f + i * 190f, -190f), new Vector2(170f, 100f));
            }
            Line(area, "TKO IGRA?", 32, Look.Teal, new Vector2(50f, -320f), new Vector2(600f, 50f));
            var one = Look.Pill(area, "1 IGRAČ", Color.white, () => { Session.Players = 1; RefreshParty(); }, 28, Look.Icon("person"));
            Look.PlacePill(one, new Vector2(0f, 1f), new Vector2(50f, -380f), new Vector2(260f, 90f));
            var two = Look.Pill(area, "2 IGRAČA", Color.white, () => { Session.Players = 2; RefreshParty(); }, 28, Look.Icon("people"));
            Look.PlacePill(two, new Vector2(0f, 1f), new Vector2(330f, -380f), new Vector2(260f, 90f));
            _partyText = Line(area, "", 26, Soft, new Vector2(640f, -320f), new Vector2(520f, 160f), TextAnchor.UpperLeft, false);
            var go = Look.Pill(area, "KRENI", Look.Green, StartParty, 46, Look.Icon("play"));
            Look.PlacePill(go, new Vector2(0.5f, 0f), new Vector2(0f, 40f), new Vector2(420f, 120f));
            _partyOne = one;
            _partyTwo = two;
        }

        Button _partyOne, _partyTwo;

        List<string> PlayableNow(bool two)
        {
            var list = new List<string>();
            foreach (var game in GameCatalog.Games)
                if (game.Ready && (!two || game.twoPlayers)) list.Add(game.scene);
            return list;
        }

        void RefreshParty()
        {
            if (_partyCounts == null) return;
            int[] counts = { 3, 5, 7 };
            for (int i = 0; i < counts.Length; i++) Tint(_partyCounts[i], counts[i] == _partyGames);
            Tint(_partyOne, Session.Players < 2);
            Tint(_partyTwo, Session.Players > 1);
            var pool = PlayableNow(Session.Players > 1);
            _partyText.text = Session.Players > 1 ? $"{Profiles.Active(0).name} i {Profiles.Active(1).name}\n{pool.Count} igara u izboru" : $"{Profiles.Active(0).name}\n{pool.Count} igara u izboru";
        }

        void StartParty() => Session.StartParty(_partyGames, PlayableNow(Session.Players > 1));

        // ---------- Tournament ----------

        RectTransform _tournamentArea;
        readonly HashSet<int> _entrants = new HashSet<int>();
        readonly HashSet<string> _tournamentGames = new HashSet<string>();

        void BuildTournament(RectTransform page)
        {
            PageTitle(page, "TURNIR");
            var back = Look.Pill(page, "NATRAG", Color.white, () => Show(Page.Modes), 30, Look.Icon("back"));
            Look.PlacePill(back, new Vector2(0f, 1f), new Vector2(40f, -130f), new Vector2(260f, 86f));
            var panel = Look.Glass(page, "Tournament", 36f, 0.88f);
            _tournamentArea = Look.PlaceGlass(panel, new Vector2(0.5f, 0.5f), new Vector2(0f, -70f), new Vector2(1700f, 760f));
        }

        void RefreshTournament()
        {
            if (_tournamentArea == null) return;
            Clear(_tournamentArea);
            var area = Area(_tournamentArea, "Content");
            if (Session.Bracket.Count == 0) TournamentSetup(area);
            else TournamentBracket(area);
        }

        void TournamentSetup(RectTransform area)
        {
            if (_entrants.Count == 0) for (int i = 0; i < Mathf.Min(4, Profiles.Count); i++) _entrants.Add(i);
            if (_tournamentGames.Count == 0) foreach (var g in PlayableNow(true)) _tournamentGames.Add(g);
            Line(area, "TKO IGRA? (2 do 8 igrača; dvoje po dvoje ispred kamere)", 30, Look.Teal, new Vector2(40f, -30f), new Vector2(1600f, 50f));
            for (int i = 0; i < Profiles.Count; i++)
            {
                int index = i;
                bool on = _entrants.Contains(i);
                var tile = Tile(area, Profiles.All[i].name, new Vector2(40f + (i % 4) * 400f, -96f - (i / 4) * 110f), new Vector2(380f, 96f), on ? Look.Teal : Cell,
                    () => { if (!_entrants.Remove(index)) _entrants.Add(index); RefreshTournament(); });
                Line(tile.transform, (on ? "✓  " : "") + Profiles.All[i].name, 30, on ? Color.white : Look.Ink, new Vector2(24f, 0f), new Vector2(340f, 96f));
            }
            if (Profiles.Count < Profiles.Max)
            {
                var add = Look.Pill(area, "+ NOVI PROFIL", Color.white, () => { int i = Profiles.Create(); if (i >= 0) _entrants.Add(i); RefreshTournament(); }, 24);
                Look.PlacePill(add, new Vector2(0f, 1f), new Vector2(40f, -330f), new Vector2(300f, 76f));
            }
            Line(area, "IGRE", 30, Look.Teal, new Vector2(40f, -420f), new Vector2(600f, 50f));
            var games = PlayableNow(true);
            for (int i = 0; i < games.Count; i++)
            {
                string scene = games[i];
                bool on = _tournamentGames.Contains(scene);
                var entry = GameCatalog.Get(scene).Value;
                var tile = Tile(area, scene, new Vector2(40f + (i % 4) * 400f, -480f - (i / 4) * 100f), new Vector2(380f, 86f), on ? Look.Orange : Cell,
                    () => { if (!_tournamentGames.Remove(scene)) _tournamentGames.Add(scene); RefreshTournament(); });
                Line(tile.transform, (on ? "✓  " : "") + entry.title, 26, on ? Color.white : Look.Ink, new Vector2(24f, 0f), new Vector2(340f, 86f));
            }
            bool ready = _entrants.Count >= 2 && _tournamentGames.Count > 0;
            var go = Look.Pill(area, "POKRENI TURNIR", ready ? Look.Green : new Color(0.75f, 0.8f, 0.79f), () =>
            {
                if (_entrants.Count < 2 || _tournamentGames.Count == 0) return;
                var list = new List<int>(_entrants);
                list.Sort();
                var chosen = new List<string>();
                foreach (var g in PlayableNow(true)) if (_tournamentGames.Contains(g)) chosen.Add(g);
                Session.StartTournament(list, chosen);
                ArcadeSfx.Play(ArcadeSfx.Go, 0.7f);
                RefreshTournament();
            }, 36, Look.Icon("trophy"));
            Look.PlacePill(go, new Vector2(1f, 0f), new Vector2(-220f, 30f), new Vector2(400f, 110f));
        }

        void TournamentBracket(RectTransform area)
        {
            int rounds = Mathf.Max(Session.TotalRounds, Session.Bracket.Count);
            float column = 1600f / Mathf.Max(rounds, 1);
            for (int r = 0; r < Session.Bracket.Count; r++)
            {
                var round = Session.Bracket[r];
                Line(area, Session.RoundName(r, rounds), 28, Look.Teal, new Vector2(40f + r * column, -26f), new Vector2(column - 20f, 44f));
                float space = 560f / Mathf.Max(round.Count, 1);
                for (int m = 0; m < round.Count; m++)
                {
                    var match = round[m];
                    var box = Tile(area, "Match", new Vector2(40f + r * column, -84f - m * space), new Vector2(Mathf.Min(column - 30f, 420f), Mathf.Min(space - 14f, 120f)), Cell);
                    string Name(int who, int score) => who < 0 ? "(slobodan)" : $"{(match.winner == who ? "<color=#" + ColorUtility.ToHtmlStringRGB(Look.Orange) + ">★ " : "")}{Profiles.All[who].name}{(match.winner == who ? "</color>" : "")}{(match.winner >= 0 && !match.Bye ? $"  {score}" : "")}";
                    Line(box.transform, Name(match.a, match.scoreA), 24, Look.Ink, new Vector2(16f, -6f), new Vector2(400f, 40f));
                    Line(box.transform, match.Bye ? "prolazi dalje" : Name(match.b, match.scoreB), 24, Look.Ink, new Vector2(16f, -44f), new Vector2(400f, 40f));
                    if (!match.Bye) Line(box.transform, GameCatalog.Get(match.game)?.title ?? match.game, 18, Soft, new Vector2(16f, -80f), new Vector2(400f, 30f), TextAnchor.MiddleLeft, false);
                }
            }
            var next = Session.NextMatch();
            if (Session.Champion >= 0)
            {
                Line(area, $"PRVAK TURNIRA: {Profiles.All[Session.Champion].name}!", 56, Look.Orange, new Vector2(40f, -640f), new Vector2(1200f, 80f));
                if (Time.frameCount > 10) Sparks.Burst(new Vector3(0f, 2.4f, 0f), Look.Yellow, 60, 4f, 0.08f);
            }
            else if (next != null)
            {
                string title = GameCatalog.Get(next.game)?.title ?? next.game;
                var play = Look.Pill(area, $"IGRAJ: {Profiles.All[next.a].name} – {Profiles.All[next.b].name} · {title}", Look.Green, Session.PlayNextMatch, 30, Look.Icon("play"));
                Look.PlacePill(play, new Vector2(0f, 0f), new Vector2(40f, 30f), new Vector2(1060f, 110f));
                ((RectTransform)play.transform.parent).pivot = new Vector2(0f, 0f);
                Line(area, $"{Profiles.All[next.a].name} stoji LIJEVO (igrač 1), {Profiles.All[next.b].name} DESNO (igrač 2).", 22, Soft, new Vector2(40f, -600f), new Vector2(1100f, 40f), TextAnchor.MiddleLeft, false);
            }
            var again = Look.Pill(area, "NOVI TURNIR", Color.white, () => { Session.Bracket.Clear(); RefreshTournament(); }, 26);
            Look.PlacePill(again, new Vector2(1f, 0f), new Vector2(-180f, 30f), new Vector2(300f, 90f));
            again.gameObject.AddComponent<SlowPress>();
        }

        // ---------- Daily challenges ----------

        RectTransform _challengeArea;

        void BuildChallenges(RectTransform page)
        {
            PageTitle(page, "IZAZOVI DANA");
            var back = Look.Pill(page, "NATRAG", Color.white, () => Show(Page.Modes), 30, Look.Icon("back"));
            Look.PlacePill(back, new Vector2(0f, 1f), new Vector2(40f, -130f), new Vector2(260f, 86f));
            var panel = Look.Glass(page, "Challenges", 36f, 0.88f);
            _challengeArea = Look.PlaceGlass(panel, new Vector2(0.5f, 0.5f), new Vector2(0f, -70f), new Vector2(1600f, 720f));
        }

        void RefreshChallenges()
        {
            if (_challengeArea == null) return;
            Clear(_challengeArea);
            var area = Area(_challengeArea, "Content");
            var profile = Profiles.Active(0);
            Line(area, $"Za: {profile.name} (razina {profile.Level})", 34, Look.Ink, new Vector2(40f, -30f), new Vector2(900f, 56f));
            var who = Look.Pill(area, "DRUGI IGRAČ ▸", Color.white, () => { Profiles.NextFor(0); RefreshChallenges(); }, 24);
            Look.PlacePill(who, new Vector2(1f, 1f), new Vector2(-180f, -30f), new Vector2(300f, 76f));
            var tasks = Session.Today(profile);
            for (int i = 0; i < tasks.Count; i++)
            {
                var task = tasks[i];
                bool done = profile.done.Contains(task.id);
                var card = Tile(area, task.id, new Vector2(40f + i * 510f, -120f), new Vector2(490f, 470f), done ? new Color(0.85f, 0.96f, 0.88f, 0.95f) : Cell);
                var entry = GameCatalog.Get(task.game);
                var art = Look.Image(card.transform, "Art", Look.Round, Color.white, true);
                Look.Radius(art, 22f);
                UiKit.Place(art.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -20f), new Vector2(450f, 200f));
                art.gameObject.AddComponent<Mask>().showMaskGraphic = true;
                if (entry.HasValue) GameArt.Make(art.rectTransform, entry.Value.art, entry.Value.color);
                var title = Look.Text(card.transform, $"{entry?.title ?? task.game}", 32, Look.Ink);
                UiKit.Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -236f), new Vector2(460f, 46f));
                var goal = Look.Text(card.transform, $"Skupi {task.target} bodova u jednoj rundi", 24, Soft, TextAnchor.MiddleCenter, false);
                UiKit.Place(goal.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -282f), new Vector2(460f, 40f));
                var reward = Look.Text(card.transform, done ? "✓ ISPUNJENO" : $"Nagrada: {task.stars} ★", 28, done ? Look.Green : Look.Orange);
                UiKit.Place(reward.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -326f), new Vector2(460f, 44f));
                var play = Look.Pill(card.transform, done ? "OPET" : "IGRAJ", done ? Color.white : Look.Green, () => Session.PlayChallenge(task), 30, Look.Icon("play"));
                Look.PlacePill(play, new Vector2(0.5f, 0f), new Vector2(0f, 16f), new Vector2(260f, 90f));
            }
            Line(area, "Novi izazovi stižu svaki dan. Zvjezdice otključavaju frizure, boje i opremu za tvoj lik.", 24, Soft, new Vector2(40f, -620f), new Vector2(1500f, 40f), TextAnchor.MiddleLeft, false);
        }
    }
}
