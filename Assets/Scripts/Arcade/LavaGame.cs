using System.Collections.Generic;
using PokretArena.Pose;
using PokretArena.UI;
using UnityEngine;
using UnityEngine.UI;

namespace PokretArena.Arcade
{
    /// <summary>
    /// Pod je lava: a grid of stone tiles over a lava pool, three wide (five for two players) and three deep. The
    /// player's feet are followed: left and right from the camera picture, forward and back from where the ankles
    /// are in the picture and how wide the shoulders look, both measured at a front and a back spot at the start.
    /// Every few seconds tiles blink and sink, and the player must step (or jump) to a tile that stays. Tiles can
    /// crack under the feet, move, sink after a while, hide a trap, or carry a bonus star. One foot on a good tile
    /// is enough; both feet off for a third of a second is a lava hit, which costs a life. Fewer tiles and less
    /// warning as the round goes on. For two: shared tiles, each in their colour, the last one standing wins.
    /// No depth camera: forward and back is an estimate from the picture (see <see cref="TestPassed"/> for its error
    /// in the simulator).
    /// </summary>
    public sealed class LavaGame : ArcadeGame, IBotGame, IMultiBot
    {
        const float Tile = 0.9f, Top = 0.3f, Grace = 0.3f, Lives = 3;
        const int Rows = 3;

        enum Kind { Stone, Cracking, Moving, Bonus, Temporary, Trap }
        enum Step { Middle, Front, Back, Play }

        sealed class Cell
        {
            public int col, row;
            public Kind kind;
            public bool solid = true;
            /// <summary>Seconds until it sinks (blinking meanwhile); below zero when not going.</summary>
            public float warn = -1f;
            /// <summary>Seconds a cracking or trap tile has been stood on, or a temporary tile has left.</summary>
            public float stood, life = -1f;
            public float sink, slide, slideDir = 1f;
            public Transform t;
            public Renderer top;
            public GameObject star, rim, cracks;
            public int claimedBy = -1;
        }

        sealed class Player
        {
            public float home, depth, depthTruth;
            public float yMid, yFront, yBack, wMid, wFront, wBack;
            public float sumY, sumW;
            public int samples;
            public int lives, col = -1, row = -1, bonuses, jumps, tiles;
            public float lava, safeFor, lastMove, survived;
            public bool @out;
            public float depthError;
            public int depthChecks;
            public readonly Transform[] markers = new Transform[2];
            public float origin;
        }

        protected override bool ScoreRival => true;
        protected override string Title => "POD JE LAVA";
        protected override bool TwoPlayers => true;
        protected override string HowTo =>
            "Pod je lava! Stoj samo na kamenim pločama.\nKad ploča trepće, ubrzo tone: prijeđi ili skoči na drugu!\nNa početku: stani u sredinu, pa korak naprijed, pa korak natrag.";
        protected override Color Accent => Look.Coral;
        protected override float RoundSeconds => 100f;
        protected override ArcadeStage.Theme Theme => ArcadeStage.Theme.Sunny(Outdoor.Place.Beach);

        readonly Player[] _players = { new Player(), new Player() };
        readonly List<Cell> _cells = new List<Cell>();
        Transform _grid;
        Material _stone, _cracked, _light, _wood, _red, _gold, _lava;
        Text _call;
        Step _step;
        float _stepTime, _wave, _period, _warning, _playTime;
        int _cols, _waves;
        bool _depthOk = true;

        public int Hits { get; private set; }

        protected override void Build()
        {
            _stone = Outdoor.Painted(Outdoor.Noise(new Color(0.45f, 0.42f, 0.4f), new Color(0.66f, 0.62f, 0.56f), 0.6f), Color.white, 0.15f);
            _cracked = Outdoor.Painted(Cracks(), Color.white, 0.1f);
            _light = Outdoor.Painted(Outdoor.Noise(new Color(0.62f, 0.7f, 0.74f), new Color(0.85f, 0.9f, 0.92f), 0.4f), Color.white, 0.3f);
            _wood = Outdoor.Painted(Outdoor.Noise(new Color(0.48f, 0.32f, 0.18f), new Color(0.68f, 0.48f, 0.28f), 0.3f), Color.white, 0.2f);
            _red = Outdoor.Paint(new Color(0.85f, 0.2f, 0.15f), 0.3f);
            _gold = Outdoor.Paint(new Color(1f, 0.78f, 0.2f), 0.7f);
            // The lava: a slowly flowing speckled orange surface; it may glow.
            _lava = Outdoor.Painted(Outdoor.Noise(new Color(0.55f, 0.06f, 0.02f), new Color(1f, 0.55f, 0.08f), 0.8f), Color.white, 0.6f, 3f);
            _lava.EnableKeyword("_EMISSION");
            _lava.SetTexture("_EmissionMap", _lava.GetTexture("_BaseMap"));
            _lava.SetColor("_EmissionColor", new Color(1f, 0.45f, 0.1f) * 0.9f);

            _grid = new GameObject("Lava Grid").transform;
            _grid.SetParent(transform, false);
            Outdoor.Solid("Lava", Neon.Cube, _lava, _grid, new Vector3(0f, 0.12f, 0f), new Vector3(7.4f, 0.04f, 4.6f), null, false);
            // A rim of dark rock around the pool.
            var rock = Outdoor.Painted(Outdoor.Noise(new Color(0.18f, 0.16f, 0.15f), new Color(0.35f, 0.31f, 0.28f), 0.7f), Color.white, 0.1f);
            Outdoor.Solid("Rim Back", Neon.Cube, rock, _grid, new Vector3(0f, 0.18f, 2.45f), new Vector3(7.8f, 0.36f, 0.4f));
            Outdoor.Solid("Rim Front", Neon.Cube, rock, _grid, new Vector3(0f, 0.18f, -2.45f), new Vector3(7.8f, 0.36f, 0.4f));
            Outdoor.Solid("Rim Left", Neon.Cube, rock, _grid, new Vector3(-3.9f, 0.18f, 0f), new Vector3(0.4f, 0.36f, 5.3f));
            Outdoor.Solid("Rim Right", Neon.Cube, rock, _grid, new Vector3(3.9f, 0.18f, 0f), new Vector3(0.4f, 0.36f, 5.3f));

            for (int p = 0; p < 2; p++)
                for (int f = 0; f < 2; f++)
                {
                    var marker = Outdoor.Solid("Foot " + (p + 1), Neon.Cylinder, Outdoor.Paint(p == 0 ? PlayersView.Colors[0] : PlayersView.Colors[1], 0.4f), transform,
                        Vector3.zero, new Vector3(0.16f, 0.006f, 0.24f), null, false);
                    _players[p].markers[f] = marker.transform;
                    marker.SetActive(false);
                }

            _call = Look.Text(ScreenRoot, "", 60, Color.white);
            var outline = _call.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0.05f, 0.22f, 0.18f, 0.9f);
            outline.effectDistance = new Vector2(3f, -3f);
            UiKit.Place(_call.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -170f), new Vector2(1300f, 90f));
            MakeGrid(3);
            Cameras();
        }

        void Cameras()
        {
            if (PlayerCount > 1) PlaceCamera(new Vector3(0f, 3.4f, -5.2f), new Vector3(0f, 0.6f, 0.6f));
            else PlaceCamera(new Vector3(0f, 2.9f, -4.3f), new Vector3(0f, 0.6f, 0.6f));
        }

        float ColX(int col) => (col - (_cols - 1) * 0.5f) * Tile;
        static float RowZ(int row) => (row - 1) * Tile;

        void MakeGrid(int cols)
        {
            foreach (var cell in _cells) Destroy(cell.t.gameObject);
            _cells.Clear();
            _cols = cols;
            for (int row = 0; row < Rows; row++)
                for (int col = 0; col < cols; col++)
                {
                    var cell = new Cell { col = col, row = row };
                    cell.t = new GameObject($"Tile {col},{row}").transform;
                    cell.t.SetParent(_grid, false);
                    var slab = Outdoor.Solid("Slab", Neon.Cube, _stone, cell.t, new Vector3(0f, -0.15f, 0f), new Vector3(Tile - 0.08f, 0.3f, Tile - 0.08f));
                    cell.top = slab.GetComponent<Renderer>();
                    cell.star = Outdoor.Solid("Star", Neon.Gem, _gold, cell.t, new Vector3(0f, 0.3f, 0f), Vector3.one * 0.22f);
                    cell.rim = Outdoor.Solid("Trap Rim", Neon.Cube, _red, cell.t, new Vector3(0f, 0.005f, 0f), new Vector3(Tile - 0.06f, 0.02f, Tile - 0.06f), null, false);
                    cell.rim.transform.localScale = new Vector3(Tile - 0.06f, 0.012f, Tile - 0.06f);
                    cell.cracks = null;
                    SetKind(cell, Kind.Stone);
                    _cells.Add(cell);
                    Place(cell);
                }
        }

        Cell CellAt(int col, int row) => col < 0 || col >= _cols || row < 0 || row >= Rows ? null : _cells[row * _cols + col];

        void SetKind(Cell cell, Kind kind)
        {
            cell.kind = kind;
            cell.stood = 0f;
            cell.life = kind == Kind.Temporary ? _period * 1.4f : -1f;
            cell.claimedBy = -1;
            cell.top.sharedMaterial = kind == Kind.Cracking ? _cracked : kind == Kind.Temporary ? _light : kind == Kind.Moving ? _wood : _stone;
            cell.star.SetActive(kind == Kind.Bonus);
            cell.rim.SetActive(kind == Kind.Trap);
        }

        void Place(Cell cell)
        {
            float x = ColX(cell.col) + cell.slide;
            cell.t.localPosition = new Vector3(x, Top - cell.sink, RowZ(cell.row));
        }

        protected override void OnPlayersChosen()
        {
            MakeGrid(PlayerCount > 1 ? 5 : 3);
            Cameras();
        }

        protected override void OnRoundStart()
        {
            ArcadeSfx.Ambience(ArcadeSfx.Bubbling, 0.3f);
            for (int p = 0; p < 2; p++)
            {
                var pl = _players[p];
                pl.lives = (int)Lives;
                pl.@out = p >= PlayerCount;
                pl.bonuses = pl.jumps = pl.tiles = 0;
                pl.lava = pl.survived = 0f;
                pl.safeFor = 2f;
                pl.col = pl.row = -1;
                pl.depthError = 0f;
                pl.depthChecks = 0;
                pl.origin = PlayerCount > 1 ? ColX(p == 0 ? 1 : 3) : 0f;
                foreach (var m in pl.markers) m.gameObject.SetActive(p < PlayerCount);
            }
            foreach (var cell in _cells)
            {
                cell.solid = true;
                cell.warn = -1f;
                cell.sink = cell.slide = 0f;
                SetKind(cell, Kind.Stone);
                Place(cell);
            }
            Hits = 0;
            _waves = 0;
            _playTime = 0f;
            _period = 6f;
            _warning = 2f;
            _depthOk = true;
            StartStep(Step.Middle);
        }

        void StartStep(Step step)
        {
            _step = step;
            _stepTime = 0f;
            foreach (var pl in _players) pl.sumY = pl.sumW = pl.samples = 0;
            _call.text = step switch
            {
                Step.Middle => "STANI NA SREDNJU PLOČU",
                Step.Front => "KORAK NAPRIJED (prema TV-u)",
                Step.Back => "KORAK NATRAG",
                _ => "",
            };
            if (step != Step.Play) ArcadeSfx.Play(ArcadeSfx.Tick, 0.6f);
        }

        protected override void OnPlay(float dt)
        {
            if (_step != Step.Play)
            {
                Calibrate(dt);
                return;
            }
            _playTime += dt;
            float progress = Mathf.Clamp01(_playTime / Mathf.Max(20f, RoundLength - 8f));
            _period = Mathf.Lerp(6f, 3f, progress) / Mathf.Sqrt(Prefs.Pace);
            _warning = Mathf.Lerp(2f, 0.8f, progress);
            _wave -= dt;
            if (_wave <= 0f)
            {
                NewWave(progress);
                _wave = _period;
            }
            UpdateCells(dt);
            int alive = 0;
            for (int p = 0; p < PlayerCount; p++)
            {
                if (_players[p].@out) continue;
                UpdatePlayer(p, dt);
                if (!_players[p].@out) alive++;
            }
            // Alone: out of lives ends the round. For two: the last one standing wins.
            if (alive == 0 || PlayerCount > 1 && alive == 1 && _players[0].@out != _players[1].@out && _playTime > 3f && LastStandingBonus()) FinishRound();
            float flow = Time.time * 0.03f;
            _lava.SetTextureOffset("_BaseMap", new Vector2(flow, flow * 0.6f));
            if (Random.value < dt * 2f)
                Sparks.Burst(new Vector3(Random.Range(-3.4f, 3.4f), 0.16f, Random.Range(-2f, 2f)), new Color(1f, 0.5f, 0.1f), 6, 0.8f, 0.05f);
        }

        bool _lastGiven;

        bool LastStandingBonus()
        {
            if (_lastGiven) return true;
            _lastGiven = true;
            int winner = _players[0].@out ? 1 : 0;
            AddScore(winner, 200, new Vector3(0f, 2.4f, 0f), PlayersView.Colors[winner], $"ZADNJI NA NOGAMA: {NameOf(winner)}! +200");
            ArcadeSfx.Play(ArcadeSfx.Cheer, 0.6f);
            return true;
        }

        // ---------- The start: three spots ----------

        void Calibrate(float dt)
        {
            _stepTime += dt;
            // The last second of each spot is measured, after a moment to get there.
            float settle = _step == Step.Middle ? 1f : 1.6f, length = settle + 1f;
            for (int p = 0; p < PlayerCount; p++)
            {
                var body = BodyOf(p);
                var pl = _players[p];
                ShowFeet(p);
                if (_stepTime < settle || !body.Visible || body.AnklePictureY < 0f) continue;
                pl.sumY += body.AnklePictureY;
                pl.sumW += body.ShoulderPictureWidth;
                pl.samples++;
                if (_step == Step.Middle) pl.home = Mathf.Lerp(pl.home, body.Hips.x, pl.samples == 1 ? 1f : 0.2f);
            }
            if (_stepTime < length) return;
            for (int p = 0; p < PlayerCount; p++)
            {
                var pl = _players[p];
                float y = pl.samples > 0 ? pl.sumY / pl.samples : 0.8f, w = pl.samples > 0 ? pl.sumW / pl.samples : 0.1f;
                if (_step == Step.Middle) { pl.yMid = y; pl.wMid = w; }
                else if (_step == Step.Front) { pl.yFront = y; pl.wFront = w; }
                else { pl.yBack = y; pl.wBack = w; }
            }
            if (_step == Step.Back)
            {
                for (int p = 0; p < PlayerCount; p++)
                {
                    var pl = _players[p];
                    bool ok = Mathf.Abs(pl.yFront - pl.yBack) > 0.02f || Mathf.Abs(pl.wFront - pl.wBack) > 0.008f;
                    _depthOk &= ok;
                    FileLog.Write($"[Lava] P{p + 1} spots: ankles back {pl.yBack:0.000} middle {pl.yMid:0.000} front {pl.yFront:0.000}, shoulders {pl.wBack:0.000}/{pl.wMid:0.000}/{pl.wFront:0.000}{(ok ? "" : " - no difference, forward/back off")}");
                }
                if (!_depthOk) ShowBanner("Naprijed-natrag se ne vidi: igraj lijevo-desno", Look.Orange, 2.5f);
                else ShowBanner("KRENI!", Look.Green, 1f);
                ArcadeSfx.Play(ArcadeSfx.Go, 0.7f);
                StartStep(Step.Play);
                _wave = 1.5f;
                _lastGiven = false;
                return;
            }
            StartStep(_step + 1);
        }

        /// <summary>How far forward the player is: 0 at the back spot, 0.5 at the middle, 1 at the front spot.</summary>
        float Depth(int p)
        {
            var pl = _players[p];
            var body = BodyOf(p);
            if (!_depthOk) return 0.5f;
            float FromSpots(float value, float back, float middle, float front)
            {
                // Two straight pieces through the three spots, so an uneven room still maps the middle right.
                if (Mathf.Abs(front - back) < 1e-4f) return 0.5f;
                bool forward = (value - middle) * (front - back) > 0f;
                float span = forward ? front - middle : middle - back;
                if (Mathf.Abs(span) < 1e-4f) return 0.5f;
                return forward ? 0.5f + 0.5f * (value - middle) / span : 0.5f - 0.5f * (middle - value) / span;
            }
            float byWidth = FromSpots(body.ShoulderPictureWidth, pl.wBack, pl.wMid, pl.wFront);
            if (body.AnklePictureY < 0f || Mathf.Abs(pl.yFront - pl.yBack) < 0.02f) return byWidth;
            float byAnkles = FromSpots(body.AnklePictureY, pl.yBack, pl.yMid, pl.yFront);
            return byAnkles * 0.65f + byWidth * 0.35f;
        }

        // ---------- Waves of sinking tiles ----------

        void NewWave(float progress)
        {
            _waves++;
            int total = _cells.Count;
            // How many tiles stay: from most of them down to a few, never fewer than the players need.
            int keep = Mathf.Max(PlayerCount + 1, Mathf.RoundToInt(Mathf.Lerp(total * 0.75f, PlayerCount > 1 ? 4f : 2f, progress)));
            var order = new List<Cell>(_cells);
            for (int i = 0; i < order.Count; i++)
            {
                int j = Random.Range(i, order.Count);
                (order[i], order[j]) = (order[j], order[i]);
            }
            // Each player keeps one reachable tile next to where they are, so there is always a way.
            var kept = new HashSet<Cell>();
            for (int p = 0; p < PlayerCount; p++)
            {
                var pl = _players[p];
                if (pl.@out) continue;
                int col = Mathf.Clamp(pl.col < 0 ? (PlayerCount > 1 ? (p == 0 ? 1 : 3) : 1) : pl.col, 0, _cols - 1), row = Mathf.Clamp(pl.row < 0 ? 1 : pl.row, 0, Rows - 1);
                int dc = Random.Range(-1, 2), dr = dc == 0 ? (Random.value < 0.5f ? -1 : 1) : 0;
                if (!_depthOk) dr = 0;
                if (dc == 0 && dr == 0) dc = 1;
                var next = CellAt(Mathf.Clamp(col + dc, 0, _cols - 1), Mathf.Clamp(row + dr, 0, Rows - 1));
                if (next != null) kept.Add(next);
            }
            foreach (var cell in order)
            {
                if (kept.Count >= keep) break;
                if (!_depthOk && cell.row != 1) continue;
                kept.Add(cell);
            }
            foreach (var cell in _cells)
            {
                bool stays = kept.Contains(cell);
                if (stays && !cell.solid)
                {
                    // Rises out of the lava with a new kind.
                    cell.solid = true;
                    cell.warn = -1f;
                    SetKind(cell, NewKind(progress));
                }
                else if (stays && cell.warn < 0f && Random.value < 0.35f) SetKind(cell, NewKind(progress));
                else if (!stays && cell.solid && cell.warn < 0f) cell.warn = _warning;
            }
            ArcadeSfx.Play(ArcadeSfx.Whoosh, 0.5f, 0.7f);
        }

        Kind NewKind(float progress)
        {
            float r = Random.value;
            if (progress < 0.15f) return r < 0.2f ? Kind.Bonus : Kind.Stone;
            if (r < 0.15f) return Kind.Bonus;
            if (r < 0.3f) return Kind.Cracking;
            if (r < 0.42f) return Kind.Temporary;
            if (r < 0.52f && progress > 0.3f) return Kind.Moving;
            if (r < 0.6f && progress > 0.45f) return Kind.Trap;
            return Kind.Stone;
        }

        void UpdateCells(float dt)
        {
            foreach (var cell in _cells)
            {
                if (cell.solid && cell.warn >= 0f)
                {
                    cell.warn -= dt;
                    // Blinks faster as it is about to go.
                    float blink = Mathf.Sin(Time.time * Mathf.Lerp(30f, 8f, Mathf.Clamp01(cell.warn / 2f)));
                    cell.top.enabled = blink > -0.4f;
                    if (cell.warn <= 0f) Sink(cell);
                }
                else cell.top.enabled = true;
                if (cell.solid && cell.kind == Kind.Temporary && cell.warn < 0f)
                {
                    cell.life -= dt;
                    if (cell.life <= 1.2f) cell.warn = Mathf.Max(0f, cell.life);
                }
                if (cell.solid && cell.kind == Kind.Moving)
                {
                    // Slides half a tile to each side and back.
                    cell.slide += cell.slideDir * dt * 0.35f;
                    if (Mathf.Abs(cell.slide) > Tile * 0.45f) cell.slideDir = -Mathf.Sign(cell.slide);
                }
                else cell.slide = Mathf.MoveTowards(cell.slide, 0f, dt);
                cell.sink = Mathf.MoveTowards(cell.sink, cell.solid ? 0f : 0.55f, dt * (cell.solid ? 1.2f : 0.9f));
                if (cell.star.activeSelf) cell.star.transform.localRotation = Quaternion.Euler(0f, Time.time * 120f, 0f);
                Place(cell);
            }
        }

        void Sink(Cell cell)
        {
            cell.solid = false;
            cell.warn = -1f;
            cell.top.enabled = true;
            cell.star.SetActive(false);
            Sparks.Burst(cell.t.position + Vector3.up * 0.1f, new Color(1f, 0.5f, 0.1f), 14, 1.4f, 0.06f);
        }

        // ---------- The players' feet ----------

        /// <summary>Where a foot is over the grid, in grid metres (x across, z deep).</summary>
        Vector2 FootAt(int p, int side, float depth)
        {
            var body = BodyOf(p);
            var pl = _players[p];
            float x = pl.origin + body.Joint(side == 0 ? BodySpace.LeftAnkle : BodySpace.RightAnkle).x - pl.home;
            float z = (depth - 0.5f) * 2f * Tile;
            return new Vector2(x, z);
        }

        Cell CellUnder(Vector2 at)
        {
            int col = Mathf.RoundToInt(at.x / Tile + (_cols - 1) * 0.5f), row = Mathf.RoundToInt(at.y / Tile + 1f);
            var cell = CellAt(col, row);
            if (cell == null) return null;
            // The tile's own edges (a moving tile is not where its column is).
            float dx = at.x - (ColX(col) + cell.slide), dz = at.y - RowZ(row);
            if (cell.kind == Kind.Moving && Mathf.Abs(dx) > Tile * 0.5f)
            {
                var beside = CellAt(col + (dx > 0f ? 1 : -1), row);
                if (beside != null && beside.kind == Kind.Moving) return beside;
            }
            return Mathf.Abs(dx) <= Tile * 0.5f + 0.04f && Mathf.Abs(dz) <= Tile * 0.5f + 0.06f ? cell : null;
        }

        static bool Safe(Cell cell) => cell != null && cell.solid && cell.sink < 0.12f;

        void UpdatePlayer(int p, float dt)
        {
            var pl = _players[p];
            var body = BodyOf(p);
            float raw = Depth(p);
            pl.depth = Mathf.Lerp(pl.depth, raw, 1f - Mathf.Exp(-dt / 0.12f));
            ShowFeet(p);
            if (!body.Visible) return;
            pl.survived += dt;
            pl.safeFor -= dt;
            // Points for staying alive.
            if (Mathf.FloorToInt(pl.survived) != Mathf.FloorToInt(pl.survived - dt)) AddPoints(p, 10);

            bool inAir = body.Rise > 0.12f;
            Cell left = CellUnder(FootAt(p, 0, pl.depth)), right = CellUnder(FootAt(p, 1, pl.depth));
            bool safe = inAir || Safe(left) || Safe(right);
            Cell on = Safe(left) ? left : Safe(right) ? right : null;
            if (on != null) StandOn(p, on, dt);
            if (safe || pl.safeFor > 0f)
            {
                pl.lava = 0f;
                return;
            }
            pl.lava += dt;
            if (pl.lava < Grace) return;
            // Both feet in the lava for a third of a second: a hit.
            pl.lava = 0f;
            pl.lives--;
            pl.safeFor = 2f;
            Hits++;
            Vector3 at = Feet3D(p);
            Sparks.Burst(at, new Color(1f, 0.45f, 0.1f), 50, 2.6f, 0.08f);
            Popup(pl.lives > 0 ? $"AU! LAVA! ({pl.lives} {(pl.lives == 1 ? "život" : "života")})" : "IZGORIO!", at + Vector3.up * 2f, Look.Coral, 64, 1.2f);
            ArcadeSfx.Play(ArcadeSfx.Sizzle, 0.9f);
            ArcadeSfx.Play(ArcadeSfx.Bad, 0.5f);
            Shake(0.05f);
            FlashScreen(new Color(1f, 0.4f, 0.1f), 0.3f);
            FileLog.Write($"[Lava] P{p + 1} lava hit at depth {pl.depth:0.00}, feet x {FootAt(p, 0, pl.depth).x:0.00}/{FootAt(p, 1, pl.depth).x:0.00}, last tile {pl.col},{pl.row}, rise {body.Rise:0.00}, lives {pl.lives}");
            if (pl.lives <= 0)
            {
                pl.@out = true;
                var avatar = AvatarOf(p);
                if (avatar != null && avatar.character != null) avatar.character.tint = new Color(0.3f, 0.3f, 0.3f, 0.6f);
                foreach (var m in pl.markers) m.gameObject.SetActive(false);
            }
        }

        void StandOn(int p, Cell cell, float dt)
        {
            var pl = _players[p];
            if (cell.col != pl.col || cell.row != pl.row)
            {
                // A new tile: a long step or a jump over a gap is worth more.
                int far = Mathf.Max(Mathf.Abs(cell.col - pl.col), Mathf.Abs(cell.row - pl.row));
                if (pl.col >= 0 && far >= 2 && Time.time - pl.lastMove < 1.2f)
                {
                    pl.jumps++;
                    AddScore(p, 25, cell.t.position + Vector3.up * 1.8f, Look.Yellow, "SKOK! +25");
                }
                else if (pl.col >= 0) AddPoints(p, 5);
                pl.col = cell.col;
                pl.row = cell.row;
                pl.tiles++;
                pl.lastMove = Time.time;
            }
            if (cell.kind == Kind.Bonus && cell.claimedBy < 0)
            {
                cell.claimedBy = p;
                pl.bonuses++;
                AddScore(p, 50, cell.t.position + Vector3.up * 1.6f, PlayerCount > 1 ? PlayersView.Colors[p] : Look.Yellow, "ZVIJEZDA! +50");
                ArcadeSfx.Play(ArcadeSfx.Combo, 0.6f);
                Sparks.Burst(cell.t.position + Vector3.up * 0.4f, new Color(1f, 0.85f, 0.3f), 30, 2.2f, 0.06f);
                SetKind(cell, Kind.Stone);
            }
            if (cell.kind == Kind.Cracking || cell.kind == Kind.Trap)
            {
                cell.stood += dt;
                float limit = cell.kind == Kind.Trap ? 0.5f : 1.6f;
                if (cell.stood > limit * 0.5f && cell.warn < 0f) cell.warn = limit * 0.5f;
            }
        }

        Vector3 Feet3D(int p)
        {
            var pl = _players[p];
            var foot = (FootAt(p, 0, pl.depth) + FootAt(p, 1, pl.depth)) * 0.5f;
            return new Vector3(foot.x, Top, foot.y);
        }

        void ShowFeet(int p)
        {
            var pl = _players[p];
            var body = BodyOf(p);
            var avatar = AvatarOf(p);
            if (body == null || avatar == null) return;
            float depth = _step == Step.Play ? pl.depth : 0.5f;
            // The character stands where the player stands over the grid.
            float z = (depth - 0.5f) * 2f * Tile;
            avatar.offset = new Vector3(pl.origin - pl.home, Top, z);
            for (int side = 0; side < 2; side++)
            {
                var at = FootAt(p, side, depth);
                pl.markers[side].position = new Vector3(at.x, Top + 0.008f, at.y);
            }
        }

        protected override int Winner()
        {
            // The one who lasted wins; if both lasted (or both burnt), by points.
            if (_players[0].@out != _players[1].@out) return _players[0].@out ? 1 : 0;
            return base.Winner();
        }

        protected override string ResultText(bool record, int best)
        {
            var pl = _players[0];
            return $"{FinalScore}|preživio {pl.survived:0} s · života {Mathf.Max(pl.lives, 0)} · zvijezda {pl.bonuses} · skokova {pl.jumps}" + (record ? "  ·  NOVI REKORD!" : $"  ·  Rekord: {best}");
        }

        protected override string TwoPlayerResult()
        {
            int winner = Winner();
            string Line(int p) => $"{NameOf(p)}: {PlayerScores[p]} ({(_players[p].@out ? "izgorio" : $"{_players[p].lives} života")}, zvijezda {_players[p].bonuses})";
            return (winner < 0 ? "NERIJEŠENO!" : $"POBJEDA: {NameOf(winner)}!") + $"|{Line(0)}\n{Line(1)}";
        }

        protected override void OnRoundEnd()
        {
            _call.text = "";
            foreach (var cell in _cells) cell.top.enabled = true;
        }

        static Texture2D _cracks;

        /// <summary>Stone with dark cracks running across it.</summary>
        static Texture2D Cracks()
        {
            if (_cracks != null) return _cracks;
            var noise = Outdoor.Noise(new Color(0.45f, 0.42f, 0.4f), new Color(0.66f, 0.62f, 0.56f), 0.6f);
            var pixels = noise.GetPixels32();
            int size = noise.width;
            var random = new System.Random(7);
            for (int line = 0; line < 6; line++)
            {
                float x = random.Next(size), y = random.Next(size), angle = (float)random.NextDouble() * Mathf.PI * 2f;
                for (int step = 0; step < 120; step++)
                {
                    angle += ((float)random.NextDouble() - 0.5f) * 0.8f;
                    x += Mathf.Cos(angle);
                    y += Mathf.Sin(angle);
                    int px = ((int)x % size + size) % size, py = ((int)y % size + size) % size;
                    for (int d = 0; d < 2; d++) pixels[py * size + (px + d) % size] = new Color32(40, 34, 30, 255);
                }
            }
            noise.SetPixels32(pixels);
            noise.Apply(true);
            noise.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return _cracks = noise;
        }

        // ---------- The simulated players: walk to a safe tile, forward and back too ----------

        readonly float[] _botZ = new float[2];
        readonly Vector2Int[] _botGoal = { new Vector2Int(-1, -1), new Vector2Int(-1, -1) };

        /// <summary>The spot a simulated player heads for: the stone tile nearest to them that is not going.</summary>
        Vector2Int Goal(int p)
        {
            var pl = _players[p];
            int col = pl.col < 0 ? (PlayerCount > 1 ? (p == 0 ? 1 : 3) : 1) : pl.col, row = pl.row < 0 ? 1 : pl.row;
            var current = CellAt(col, row);
            if (current != null && current.solid && current.warn < 0f && current.kind != Kind.Cracking && current.kind != Kind.Trap && current.kind != Kind.Moving
                && (_botGoal[p].x < 0 || _botGoal[p] == new Vector2Int(col, row))) return new Vector2Int(col, row);
            Cell best = null;
            float bestDistance = float.MaxValue;
            foreach (var cell in _cells)
            {
                if (!cell.solid || cell.warn >= 0f || cell.kind == Kind.Moving || cell.kind == Kind.Trap) continue;
                if (!_depthOk && cell.row != 1) continue;
                // Two players keep to their own side.
                if (PlayerCount > 1 && (p == 0 ? cell.col > 1 : cell.col < 3)) continue; // never the same tile: one would hide the other
                float d = Mathf.Abs(cell.col - col) + Mathf.Abs(cell.row - row) * 1.2f + (cell.kind == Kind.Bonus ? -0.8f : 0f);
                if (d < bestDistance) { bestDistance = d; best = cell; }
            }
            return best != null ? new Vector2Int(best.col, best.row) : new Vector2Int(col, row);
        }

        public Vector3? BotHand(int side) => null;
        public float? BotStep() => null;
        public float BotLift() => 0f;

        public void Drive(PoseSimulator[] simulators)
        {
            for (int p = 0; p < simulators.Length; p++)
            {
                var body = p == 0 ? Body : PlayerCount > 1 ? Body2 : null;
                if (body == null) continue;
                var pl = _players[p];
                var sim = simulators[p];
                // At the start: the three spots, one metre apart.
                float wantZ = 0f;
                float? step = null;
                if (Current == Phase.Play && _step == Step.Front) wantZ = 0.9f;
                else if (Current == Phase.Play && _step == Step.Back) wantZ = -0.9f;
                else if (Current == Phase.Play && _step == Step.Play && !pl.@out)
                {
                    var goal = Goal(p);
                    _botGoal[p] = goal;
                    wantZ = (goal.y - 1) * 0.9f;
                    step = pl.home + ColX(goal.x) - pl.origin;
                }
                _botZ[p] = Mathf.MoveTowards(_botZ[p], wantZ, Time.deltaTime * 1.6f);
                sim.BodyZ = _botZ[p];
                pl.depthTruth = 0.5f + _botZ[p] / 1.8f;
                if (Current == Phase.Play && _step == Step.Play && body.Visible)
                {
                    pl.depthError += Mathf.Abs(pl.depth - pl.depthTruth) * 1.8f;
                    pl.depthChecks++;
                }
                // Crossing a gap: a hop, as a person would.
                float hop = Current == Phase.Play && _step == Step.Play && pl.lava > 0.04f ? 0.32f : 0f;
                BotDriver.Drive(sim, side => null, step, hop);
            }
        }

        public bool TestPassed(out string summary)
        {
            string Error(int p) => _players[p].depthChecks > 0 ? $"{_players[p].depthError / _players[p].depthChecks:0.00} m" : "–";
            summary = $"players {PlayerCount}, waves {_waves}, depth from the picture {(_depthOk ? "on" : "OFF")}: " + string.Join("; ", System.Array.ConvertAll(new[] { 0, 1 }, p =>
                p < PlayerCount ? $"P{p + 1} survived {_players[p].survived:0} s, lives {_players[p].lives}, tiles {_players[p].tiles}, stars {_players[p].bonuses}, jumps {_players[p].jumps}, forward/back estimate off by {Error(p)} on average" : "")).TrimEnd(' ', ';');
            bool ok = _waves >= 3 && _depthOk;
            for (int p = 0; p < PlayerCount; p++) ok &= _players[p].lives >= 2 && _players[p].tiles >= 3 && _players[p].depthChecks > 0 && _players[p].depthError / _players[p].depthChecks < 0.3f;
            return ok;
        }

        protected override void OnAnyFrame(float dt)
        {
            if (Current != Phase.Play)
                for (int p = 0; p < 2; p++)
                    if (AvatarOf(p) != null) AvatarOf(p).offset = new Vector3(_players[p].origin - _players[p].home, Top, 0f);
        }
    }
}
