using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;

namespace CasinoOverlay
{
    public static class Loader
    {
        private static GameObject go;

        public static void Start()
        {
            try
            {
                UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
                UnityEngine.SceneManagement.SceneManager.activeSceneChanged += OnSceneChanged;
                Debug.Log("[CasinoOverlay] 注入完成");
            }
            catch (Exception e)
            {
                Debug.LogError("[CasinoOverlay] 启动失败: " + e);
            }
        }

        private static void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
        {
            Ensure();
        }

        private static void OnSceneChanged(UnityEngine.SceneManagement.Scene from, UnityEngine.SceneManagement.Scene to)
        {
            Ensure();
        }

        private static void Ensure()
        {
            try
            {
                if (go != null) return;
                go = new GameObject("CasinoOverlay");
                go.hideFlags = HideFlags.HideAndDontSave;
                UnityEngine.Object.DontDestroyOnLoad(go);
                go.AddComponent<Overlay>();
                Debug.Log("[CasinoOverlay] 挂载 " + (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name ?? ""));
            }
            catch (Exception e)
            {
                Debug.LogError("[CasinoOverlay] 挂载失败: " + e);
            }
        }
    }

    public sealed class Overlay : MonoBehaviour
    {
        private const BindingFlags Any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        private static readonly string[] SymZh = { "杯", "圆环", "箱子", "锤子", "金币", "飞机" };
        private static readonly string[] SymDev = { "cup", "donut", "suitcase", "hammer", "coin", "plane" };
        private static readonly int[] WheelHalf = { 20, 0, 1, 0, 3, 0, 1, 0, 1, 0, 1, 0, 2, 0, 1, 0 };

        private Type tMines, tBJ, tSlots, tWheel, tRace, tRoulette, tPenguin;
        private Type tGame, tRules, tDev, tDevMenu, tPlayer, tMinesRound, tBJRound;

        private FieldInfo fLayout, fMRound, fTiles;
        private FieldInfo fHole, fBRound, fBRoot;
        private FieldInfo fPenguinNext;
        private FieldInfo rPhase, rMines, rPicks, rOpen;
        private FieldInfo bPhase, bDCards, bDCount;
        private FieldInfo fListed;
        private PropertyInfo pIsServerM, pIsServerB, pGSInstance, pMoney, pGSIsServer, pLocal;
        private MethodInfo mApplyAccess, mMultText, mServerAddMoney;

        private readonly Dictionary<Type, MethodInfo> devCache = new Dictionary<Type, MethodInfo>();

        private UnityEngine.Object[] mines = new UnityEngine.Object[0];
        private UnityEngine.Object[] tables = new UnityEngine.Object[0];
        private UnityEngine.Object[] penguins = new UnityEngine.Object[0];

        private bool ready, unlocked, reported;
        private static bool esp = true;
        private static bool safe;
        private static bool penguinSafe;
        private static bool showHole = true;
        private static bool menuOpen;

        private static int bet = 1000;
        private static int slot0 = 5, slot1 = 5, slot2 = 5;
        private static int wheelSeg = 0;
        private static int rouletteNum = 17;
        private static int raceLane = 0;
        private static string moneyText = "100000";

        private const int MoneyMax = 1000000000;
        private static bool moneyLock;
        private static int moneyTarget = 100000;
        private static bool prefsLoaded;

        private string toastText;
        private float toastUntil;
        private int tick;

        private GUIStyle labelStyle, centerStyle, btnStyle, winStyle, smallStyle, fieldStyle;
        private Rect winRect = new Rect(30f, 50f, 486f, 532f);

        private void Update()
        {
            if (!ready && !Init())
            {
                if (!reported)
                {
                    reported = true;
                    Debug.LogWarning("[CasinoOverlay] 赌场类型未找到");
                }
                return;
            }

            tick++;
            LoadPrefs();
            if (!reported)
            {
                reported = true;
                Debug.Log("[CasinoOverlay] 运行中 mines=" + mines.Length + " bj=" + tables.Length);
            }

            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.insertKey.wasPressedThisFrame) SetMenu(!menuOpen);

                if (kb.leftAltKey.isPressed)
                {
                    if (kb.digit1Key.wasPressedThisFrame) esp = !esp;
                    if (kb.digit2Key.wasPressedThisFrame) safe = !safe;
                    if (kb.digit3Key.wasPressedThisFrame) penguinSafe = !penguinSafe;
                    if (kb.digit4Key.wasPressedThisFrame) AddMoney(1000);
                    if (kb.digit5Key.wasPressedThisFrame) AddMoney(10000);
                    if (kb.digit6Key.wasPressedThisFrame) AddMoney(1000000);
                }
            }

            if (menuOpen)
            {
                Cursor.visible = true;
                Cursor.lockState = CursorLockMode.None;
            }

            if (!unlocked) UnlockDevMenu();
            if (tick % 20 == 1) Rescan();
            if (tick % 30 == 5) KeepMoney();
            if (safe) ForceSafe();
            if (penguinSafe) ForcePenguin();
            if (toastText != null && Time.unscaledTime > toastUntil) toastText = null;
        }

        private static Type Find(string fullName)
        {
            Type t = Type.GetType(fullName + ", Assembly-CSharp", false);
            if (t != null) return t;
            Assembly[] all = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < all.Length; i++)
            {
                try
                {
                    t = all[i].GetType(fullName, false);
                    if (t != null) return t;
                }
                catch { }
            }
            return null;
        }

        private bool Init()
        {
            tMines = Find("Mayday.Airport.CasinoMines");
            tBJ = Find("Mayday.Airport.CasinoBlackjack");
            tSlots = Find("Mayday.Airport.CasinoSlots");
            tWheel = Find("Mayday.Airport.CasinoWheel");
            tRace = Find("Mayday.Airport.CasinoRace");
            tRoulette = Find("Mayday.Airport.CasinoRoulette");
            tPenguin = Find("Mayday.Airport.CasinoPenguin");
            tGame = Find("Mayday.GameState");
            tRules = Find("Mayday.Airport.CasinoMinesRules");
            tDev = Find("Mayday.UI.DevAccess");
            tDevMenu = Find("Mayday.UI.DevMenu");
            tPlayer = Find("Mayday.PlayerNet");
            tMinesRound = Find("Mayday.Airport.MinesRound");
            tBJRound = Find("Mayday.Airport.BlackjackRound");

            if (tMines == null || tBJ == null || tGame == null) return false;

            try
            {
                fLayout = tMines.GetField("serverLayout", Any);
                fMRound = tMines.GetField("round", Any);
                fTiles = tMines.GetField("tiles", Any);
                pIsServerM = tMines.GetProperty("isServer", Any);

                fHole = tBJ.GetField("holeRank", Any);
                fBRound = tBJ.GetField("round", Any);
                fBRoot = tBJ.GetField("root", Any);
                pIsServerB = tBJ.GetProperty("isServer", Any);

                if (tPenguin != null) fPenguinNext = tPenguin.GetField("forcedNext", Any);

                pGSInstance = tGame.GetProperty("Instance", Any);
                pMoney = tGame.GetProperty("NetworkMoney", Any);
                pGSIsServer = tGame.GetProperty("isServer", Any);

                if (tPlayer != null) pLocal = tPlayer.GetProperty("Local", Any);

                if (tMinesRound != null)
                {
                    rPhase = tMinesRound.GetField("phase", Any);
                    rMines = tMinesRound.GetField("mines", Any);
                    rPicks = tMinesRound.GetField("picks", Any);
                    rOpen = tMinesRound.GetField("open", Any);
                }

                if (tBJRound != null)
                {
                    bPhase = tBJRound.GetField("phase", Any);
                    bDCards = tBJRound.GetField("dCards", Any);
                    bDCount = tBJRound.GetField("dCount", Any);
                }

                if (tRules != null) mMultText = tRules.GetMethod("MultText", Any);
                if (tDev != null) fListed = tDev.GetField("listedDecision", Any);
                if (tDevMenu != null) mApplyAccess = tDevMenu.GetMethod("ApplyAccess", Any);
                if (tGame != null) mServerAddMoney = tGame.GetMethod("ServerAddMoney", Any);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[CasinoOverlay] 反射失败: " + e.Message);
            }

            ready = fLayout != null && fMRound != null && fTiles != null && rPhase != null;
            if (ready) Rescan();
            return ready;
        }

        private void Rescan()
        {
            try
            {
                mines = FindAll(tMines);
                tables = FindAll(tBJ);
                penguins = tPenguin != null ? FindAll(tPenguin) : new UnityEngine.Object[0];
            }
            catch (Exception e)
            {
                Debug.LogWarning("[CasinoOverlay] 扫描失败: " + e.Message);
            }
        }

        private static UnityEngine.Object[] FindAll(Type t)
        {
            try
            {
                return UnityEngine.Object.FindObjectsByType(t, FindObjectsSortMode.None);
            }
            catch
            {
                return Resources.FindObjectsOfTypeAll(t);
            }
        }

        private void UnlockDevMenu()
        {
            try
            {
                if (fListed != null) fListed.SetValue(null, 1);
                if (mApplyAccess != null) mApplyAccess.Invoke(null, null);
                unlocked = true;
            }
            catch (Exception e)
            {
                unlocked = true;
                Debug.LogWarning("[CasinoOverlay] 解锁失败: " + e.Message);
            }
        }

        private void AddMoney(int amount)
        {
            try
            {
                object gs = GameStateObj();
                if (gs == null) return;
                if (!IsHost(gs)) { Toast("非房主"); return; }

                int cur = (int)pMoney.GetValue(gs);
                long next = (long)cur + amount;
                ApplyMoney(gs, next);
                Toast("+" + amount);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[CasinoOverlay] 加钱失败: " + e.Message);
            }
        }

        private object GameStateObj()
        {
            try { return pGSInstance != null ? pGSInstance.GetValue(null) : null; }
            catch { return null; }
        }

        private bool IsHost(object gs)
        {
            try { return pGSIsServer == null || (bool)pGSIsServer.GetValue(gs); }
            catch { return false; }
        }

        private void ApplyMoney(object gs, long value)
        {
            if (value > MoneyMax) value = MoneyMax;
            if (value < 0) value = 0;
            moneyTarget = (int)value;
            moneyText = moneyTarget.ToString();
            moneyLock = true;
            WriteMoney(gs, moneyTarget);
            SavePrefs();
        }

        private void WriteMoney(object gs, int target)
        {
            if (gs == null || pMoney == null) return;
            int cur = (int)pMoney.GetValue(gs);
            int delta = target - cur;
            if (delta == 0) return;

            if (mServerAddMoney != null)
            {
                try
                {
                    mServerAddMoney.Invoke(gs, new object[] { delta, "ledger.dev", null });
                    if ((int)pMoney.GetValue(gs) == target) return;
                }
                catch { }
            }

            try { pMoney.SetValue(gs, target); }
            catch (Exception e) { Debug.LogWarning("[CasinoOverlay] 设钱失败: " + e.Message); }
        }

        private void KeepMoney()
        {
            LoadPrefs();
            if (!moneyLock || moneyTarget <= 0) return;
            object gs = GameStateObj();
            if (gs == null || pMoney == null) return;
            if (!IsHost(gs)) return;

            try
            {
                if ((int)pMoney.GetValue(gs) < moneyTarget) WriteMoney(gs, moneyTarget);
            }
            catch { }
        }

        private static void LoadPrefs()
        {
            if (prefsLoaded) return;
            prefsLoaded = true;
            try
            {
                moneyLock = PlayerPrefs.GetInt("co.lock", 0) == 1;
                int t = PlayerPrefs.GetInt("co.target", 100000);
                if (t < 0) t = 0;
                moneyTarget = t > 0 ? t : 100000;
                moneyText = moneyTarget.ToString();
            }
            catch { }
        }

        private static void SavePrefs()
        {
            try
            {
                PlayerPrefs.SetInt("co.lock", moneyLock ? 1 : 0);
                PlayerPrefs.SetInt("co.target", moneyTarget);
                PlayerPrefs.Save();
            }
            catch { }
        }

        private void ForceSafe()
        {
            for (int i = 0; i < mines.Length; i++)
            {
                UnityEngine.Object o = mines[i];
                if (o == null) continue;
                try
                {
                    if (pIsServerM != null && !(bool)pIsServerM.GetValue(o)) continue;
                    object r = fMRound.GetValue(o);
                    if (r == null) continue;
                    if ((byte)rPhase.GetValue(r) != 1) continue;
                    fLayout.SetValue(o, 0);
                }
                catch { }
            }
        }

        private void ForcePenguin()
        {
            if (fPenguinNext == null) return;
            for (int i = 0; i < penguins.Length; i++)
            {
                UnityEngine.Object o = penguins[i];
                if (o == null) continue;
                try { fPenguinNext.SetValue(o, 0); }
                catch { }
            }
        }

        private void SetMenu(bool open)
        {
            menuOpen = open;
            Cursor.visible = open;
            Cursor.lockState = open ? CursorLockMode.None : CursorLockMode.Locked;
        }

        private object LocalPlayer()
        {
            try { return pLocal != null ? pLocal.GetValue(null) : null; }
            catch { return null; }
        }

        private UnityEngine.Object Nearest(Type t)
        {
            UnityEngine.Object[] arr = FindAll(t);
            Camera cam = Camera.main;
            Vector3 p = cam != null ? cam.transform.position : Vector3.zero;
            UnityEngine.Object best = null;
            float bestD = float.MaxValue;
            for (int i = 0; i < arr.Length; i++)
            {
                UnityEngine.Object o = arr[i];
                if (o == null) continue;
                Component c = o as Component;
                if (c == null) continue;
                float d = Vector3.Distance(c.transform.position, p);
                if (d < bestD) { bestD = d; best = o; }
            }
            return best;
        }

        private void Dev(Type t, params string[] args)
        {
            if (t == null) { Toast("没有机台"); return; }
            object who = LocalPlayer();
            if (who == null) { Toast("不在游戏"); return; }
            UnityEngine.Object inst = Nearest(t);
            if (inst == null) { Toast("附近没机台"); return; }

            MethodInfo m;
            if (!devCache.TryGetValue(t, out m))
            {
                m = t.GetMethod("DevCommand", Any);
                devCache[t] = m;
            }
            if (m == null) return;

            try
            {
                string r = m.Invoke(inst, new object[] { args, who }) as string;
                Toast(r);
                Debug.Log("[CasinoOverlay] " + string.Join(" ", args) + " -> " + r);
            }
            catch (Exception e)
            {
                Toast("执行失败");
                Debug.LogWarning("[CasinoOverlay] dev: " + e.Message);
            }
        }

        private void Toast(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            toastText = text;
            toastUntil = Time.unscaledTime + 4f;
        }

        private void Bet(Type t)
        {
            Dev(t, "amount", bet.ToString());
        }

        private void SlotsSpin()
        {
            Bet(tSlots);
            Dev(tSlots, "spin", SymDev[slot0], SymDev[slot1], SymDev[slot2]);
        }

        private void WheelSpin()
        {
            Bet(tWheel);
            Dev(tWheel, "spin", wheelSeg.ToString());
        }

        private void RouletteSpin(string spot, int number)
        {
            Bet(tRoulette);
            Dev(tRoulette, "chip", spot);
            Dev(tRoulette, "spin", number.ToString());
        }

        private void RaceGo()
        {
            Bet(tRace);
            string lane = raceLane.ToString();
            Dev(tRace, "race", "pick", lane);
            Dev(tRace, "race", "go", lane);
        }

        private void PenguinOne(bool crack)
        {
            if (fPenguinNext == null) { Toast("没有机台"); return; }
            UnityEngine.Object inst = Nearest(tPenguin);
            if (inst == null) { Toast("附近没机台"); return; }
            try
            {
                fPenguinNext.SetValue(inst, crack ? 1 : 0);
                Toast(crack ? "下一步爆" : "下一步安全");
            }
            catch (Exception e) { Debug.LogWarning("[CasinoOverlay] " + e.Message); }
        }

        private void OnGUI()
        {
            EnsureStyles();
            Labels.Init();

            if (menuOpen)
            {
                Cursor.visible = true;
                Cursor.lockState = CursorLockMode.None;
                winRect = GUI.Window(0x4D43, winRect, DrawMenu, new GUIContent("CASINO"), winStyle);
            }

            if (Event.current.type != EventType.Repaint) return;

            if (!menuOpen)
            {
                Fill(new Rect(8f, 8f, 92f, 24f), new Color(0f, 0f, 0f, 0.5f));
                Labels.Draw(new Rect(12f, 8f, 44f, 24f), "菜单", new Color(1f, 0.88f, 0.35f), TextAnchor.MiddleLeft);
                GUI.Label(new Rect(56f, 8f, 44f, 24f), "Insert", smallStyle);
            }

            if (toastText != null)
            {
                float w = 660f;
                Rect tr = new Rect((Screen.width - w) * 0.5f, Screen.height - 96f, w, 26f);
                Fill(tr, new Color(0f, 0f, 0f, 0.62f));
                Labels.Draw(tr, toastText, Color.white, TextAnchor.MiddleCenter);
            }

            if (!esp) return;

            Camera cam = Camera.main;
            if (cam == null) return;

            DrawMines(cam);
            DrawBlackjack(cam);
        }

        private void DrawMenu(int id)
        {
            float y = 6f;

            if (Btn(10f, y, 74f, 24f, "加一千")) AddMoney(1000);
            if (Btn(88f, y, 74f, 24f, "加一万")) AddMoney(10000);
            if (Btn(166f, y, 80f, 24f, "加十万")) AddMoney(100000);
            if (Btn(250f, y, 80f, 24f, "加百万")) AddMoney(1000000);
            moneyText = GUI.TextField(new Rect(334f, y, 74f, 24f), moneyText, 12, fieldStyle);
            if (Btn(412f, y, 52f, 24f, "设为")) SetMoneyFromText();
            y += 30f;

            if (Toggle(10f, y, 110f, 24f, "透视", esp)) esp = !esp;
            if (Toggle(124f, y, 110f, 24f, "必赢", safe)) safe = !safe;
            if (Toggle(238f, y, 110f, 24f, "企鹅", penguinSafe)) penguinSafe = !penguinSafe;
            if (Toggle(352f, y, 110f, 24f, "暗牌", showHole)) showHole = !showHole;
            y += 30f;

            if (Toggle(10f, y, 110f, 24f, "锁钱", moneyLock)) { moneyLock = !moneyLock; SavePrefs(); }
            Labels.Draw(new Rect(124f, y, 60f, 24f), "保底", Gold, TextAnchor.MiddleLeft);
            Txt(186f, y, 120f, 24f, moneyTarget.ToString());
            y += 30f;

            Labels.Draw(new Rect(10f, y, 50f, 24f), "注额", Gold, TextAnchor.MiddleLeft);
            if (Btn(62f, y, 30f, 24f, "-")) bet = Mathf.Max(100, bet / 10);
            Txt(96f, y, 110f, 24f, bet.ToString());
            if (Btn(210f, y, 30f, 24f, "+")) bet = Mathf.Min(10000000, bet * 10);
            y += 34f;

            Labels.Draw(new Rect(10f, y, 80f, 22f), "老虎机", Small, TextAnchor.MiddleLeft);
            y += 20f;
            SlotRow(y, "左轮", ref slot0); y += 28f;
            SlotRow(y, "中轮", ref slot1); y += 28f;
            SlotRow(y, "右轮", ref slot2);
            if (Btn(258f, y, 120f, 56f, "三同转")) SlotsSpin();
            y += 62f;

            Labels.Draw(new Rect(10f, y, 80f, 22f), "转盘", Small, TextAnchor.MiddleLeft);
            y += 20f;
            Labels.Draw(new Rect(10f, y, 50f, 24f), "段位", Gold, TextAnchor.MiddleLeft);
            if (Btn(62f, y, 30f, 24f, "-")) wheelSeg = (wheelSeg + 15) % 16;
            Txt(96f, y, 60f, 24f, wheelSeg.ToString());
            if (Btn(160f, y, 30f, 24f, "+")) wheelSeg = (wheelSeg + 1) % 16;
            Txt(196f, y, 70f, 24f, "x" + (WheelHalf[wheelSeg] / 2f).ToString("0.##"));
            if (Btn(272f, y, 70f, 24f, "转")) WheelSpin();
            y += 30f;

            Labels.Draw(new Rect(10f, y, 80f, 22f), "轮盘", Small, TextAnchor.MiddleLeft);
            y += 20f;
            Labels.Draw(new Rect(10f, y, 50f, 24f), "号码", Gold, TextAnchor.MiddleLeft);
            if (Btn(62f, y, 30f, 24f, "-")) rouletteNum = rouletteNum <= 0 ? 36 : rouletteNum - 1;
            Txt(96f, y, 60f, 24f, rouletteNum.ToString());
            if (Btn(160f, y, 30f, 24f, "+")) rouletteNum = rouletteNum >= 36 ? 0 : rouletteNum + 1;
            if (Btn(196f, y, 120f, 24f, "押号开转")) RouletteSpin(rouletteNum.ToString(), rouletteNum);
            y += 28f;
            if (Btn(10f, y, 66f, 24f, "红")) RouletteSpin("red", 1);
            if (Btn(80f, y, 66f, 24f, "黑")) RouletteSpin("black", 2);
            if (Btn(150f, y, 66f, 24f, "单")) RouletteSpin("odd", 1);
            if (Btn(220f, y, 66f, 24f, "双")) RouletteSpin("even", 2);
            if (Btn(290f, y, 66f, 24f, "大")) RouletteSpin("high", 36);
            if (Btn(360f, y, 66f, 24f, "小")) RouletteSpin("low", 1);
            if (Btn(430f, y, 46f, 24f, "清")) Dev(tRoulette, "force", "off");
            y += 32f;

            Labels.Draw(new Rect(10f, y, 80f, 22f), "赛小鸡", Small, TextAnchor.MiddleLeft);
            y += 20f;
            Labels.Draw(new Rect(10f, y, 50f, 24f), "车道", Gold, TextAnchor.MiddleLeft);
            if (Btn(62f, y, 30f, 24f, "-")) raceLane = (raceLane + 3) % 4;
            Txt(96f, y, 60f, 24f, (raceLane + 1).ToString());
            if (Btn(160f, y, 30f, 24f, "+")) raceLane = (raceLane + 1) % 4;
            if (Btn(196f, y, 120f, 24f, "押注开跑")) RaceGo();
            y += 32f;

            Labels.Draw(new Rect(10f, y, 80f, 22f), "企鹅", Small, TextAnchor.MiddleLeft);
            y += 20f;
            if (Btn(10f, y, 110f, 24f, "下一步安全")) PenguinOne(false);
            if (Btn(124f, y, 110f, 24f, "下一步爆")) PenguinOne(true);
            if (Btn(238f, y, 130f, 24f, "每步安全")) penguinSafe = !penguinSafe;
            y += 34f;

            GUI.DragWindow(new Rect(0f, 0f, 486f, 22f));
        }

        private void SlotRow(float y, string name, ref int idx)
        {
            Labels.Draw(new Rect(10f, y, 50f, 24f), name, Gold, TextAnchor.MiddleLeft);
            if (Btn(62f, y, 30f, 24f, "<")) idx = (idx + 5) % 6;
            Labels.Draw(new Rect(96f, y, 90f, 24f), SymZh[idx], Gold, TextAnchor.MiddleCenter);
            if (Btn(190f, y, 30f, 24f, ">")) idx = (idx + 1) % 6;
        }

        private void SetMoneyFromText()
        {
            int v;
            if (!int.TryParse(moneyText, out v)) { Toast("金额无效"); return; }
            try
            {
                object gs = GameStateObj();
                if (gs == null || pMoney == null) return;
                if (!IsHost(gs)) { Toast("非房主"); return; }
                ApplyMoney(gs, v);
                Toast("=" + moneyTarget);
            }
            catch (Exception e) { Debug.LogWarning("[CasinoOverlay] 设钱失败: " + e.Message); }
        }

        private bool Btn(float x, float y, float w, float h, string text)
        {
            bool hit = GUI.Button(new Rect(x, y, w, h), GUIContent.none, btnStyle);
            Labels.Draw(new Rect(x, y, w, h), text, Gold, TextAnchor.MiddleCenter);
            return hit;
        }

        private bool Toggle(float x, float y, float w, float h, string text, bool on)
        {
            Color prev = GUI.backgroundColor;
            GUI.backgroundColor = on ? new Color(0.42f, 0.78f, 0.42f) : new Color(0.5f, 0.5f, 0.5f);
            bool hit = GUI.Button(new Rect(x, y, w, h), GUIContent.none, btnStyle);
            GUI.backgroundColor = prev;
            Labels.Draw(new Rect(x + 6f, y, w - 34f, h), text, Gold, TextAnchor.MiddleLeft);
            Labels.Draw(new Rect(x + w - 30f, y, 24f, h), on ? "开" : "关", on ? new Color(0.55f, 1f, 0.55f) : new Color(0.72f, 0.72f, 0.72f), TextAnchor.MiddleCenter);
            return hit;
        }

        private void Txt(float x, float y, float w, float h, string text)
        {
            GUI.Label(new Rect(x, y, w, h), text, centerStyle);
        }

        private void DrawMines(Camera cam)
        {
            for (int k = 0; k < mines.Length; k++)
            {
                UnityEngine.Object o = mines[k];
                if (o == null) continue;
                try
                {
                    object r = fMRound.GetValue(o);
                    if (r == null || (byte)rPhase.GetValue(r) != 1) continue;

                    int mask = (int)fLayout.GetValue(o);
                    if (mask == 0) continue;

                    Array tiles = fTiles.GetValue(o) as Array;
                    if (tiles == null) continue;

                    for (int i = 0; i < tiles.Length && i < 25; i++)
                    {
                        if ((mask & (1 << i)) == 0) continue;
                        Component b = tiles.GetValue(i) as Component;
                        if (b == null) continue;
                        Vector3 sp = cam.WorldToScreenPoint(b.transform.position);
                        if (sp.z <= 0f) continue;
                        float y = Screen.height - sp.y;
                        Rect box = new Rect(sp.x - 17f, y - 17f, 34f, 34f);
                        Fill(box, new Color(1f, 0.1f, 0.1f, 0.30f));
                        Frame(box, new Color(1f, 0.25f, 0.25f, 0.95f), 2f);
                        GUI.Label(box, "X", centerStyle);
                    }

                    Component mc = o as Component;
                    if (mc != null)
                    {
                        byte m = (byte)rMines.GetValue(r);
                        byte picks = (byte)rPicks.GetValue(r);
                        int op = (int)rOpen.GetValue(r);
                        Vector3 top = cam.WorldToScreenPoint(mc.transform.position + Vector3.up * 1.7f);
                        if (top.z > 0f)
                        {
                            string next = "";
                            if (mMultText != null)
                            {
                                try { next = (string)mMultText.Invoke(null, new object[] { (int)m, picks + 1 }); } catch { }
                            }
                            string text = m + "雷 开" + CountBits(op) + " " + (next.Length > 0 ? "下一格 " + next : "满格");
                            Labels.Draw(new Rect(top.x - 100f, Screen.height - top.y, 200f, 24f), text, Color.white, TextAnchor.MiddleCenter);
                        }
                    }
                }
                catch { }
            }
        }

        private void DrawBlackjack(Camera cam)
        {
            if (!showHole) return;

            for (int k = 0; k < tables.Length; k++)
            {
                UnityEngine.Object o = tables[k];
                if (o == null) continue;
                try
                {
                    if (pIsServerB != null && !(bool)pIsServerB.GetValue(o)) continue;

                    object r = fBRound.GetValue(o);
                    if (r == null || (byte)bPhase.GetValue(r) != 1) continue;

                    int hole = (int)fHole.GetValue(o);
                    byte dCount = (byte)bDCount.GetValue(r);
                    if (hole == 0 || dCount >= 2) continue;

                    ulong dc = (ulong)bDCards.GetValue(r);
                    int up = (int)(dc & 0xF);
                    int total = HandTotal(up, hole);

                    Transform root = fBRoot != null ? fBRoot.GetValue(o) as Transform : null;
                    Component mc = o as Component;
                    Vector3 world = (root != null ? root.position : (mc != null ? mc.transform.position : Vector3.zero)) + Vector3.up * 1.25f;
                    Vector3 sp = cam.WorldToScreenPoint(world);
                    if (sp.z <= 0f) continue;

                    bool bj = total == 21 && dCount == 1;
                    string text = "暗牌 " + RankName(hole) + "   庄 " + total + (bj ? "  BJ" : "");
                    Rect box = new Rect(sp.x - 110f, Screen.height - sp.y, 220f, 26f);
                    Fill(box, new Color(0f, 0f, 0f, 0.55f));
                    Frame(box, bj ? new Color(1f, 0.85f, 0.2f, 0.95f) : new Color(0.35f, 0.85f, 1f, 0.85f), 1.5f);
                    Labels.Draw(box, text, Color.white, TextAnchor.MiddleCenter);
                }
                catch { }
            }
        }

        private static int HandTotal(int a, int b)
        {
            int hard = 0;
            bool ace = false;
            for (int i = 0; i < 2; i++)
            {
                int rank = i == 0 ? a : b;
                if (rank == 1) { ace = true; hard += 1; }
                else hard += rank > 10 ? 10 : rank;
            }
            return ace && hard + 10 <= 21 ? hard + 10 : hard;
        }

        private static string RankName(int rank)
        {
            if (rank == 1) return "A";
            if (rank == 11) return "J";
            if (rank == 12) return "Q";
            if (rank == 13) return "K";
            return rank.ToString();
        }

        private static int CountBits(int v)
        {
            int n = 0;
            uint u = (uint)v;
            while (u != 0) { u &= u - 1; n++; }
            return n;
        }

        private static Color Gold
        {
            get { return new Color(1f, 0.88f, 0.35f, 1f); }
        }

        private static Color Small
        {
            get { return new Color(0.86f, 0.86f, 0.86f, 1f); }
        }

        private void EnsureStyles()
        {
            if (labelStyle == null)
            {
                labelStyle = new GUIStyle(GUI.skin.label);
                labelStyle.fontSize = 13;
                labelStyle.alignment = TextAnchor.MiddleLeft;
                labelStyle.normal.textColor = Gold;
            }
            if (centerStyle == null)
            {
                centerStyle = new GUIStyle(GUI.skin.label);
                centerStyle.fontSize = 15;
                centerStyle.alignment = TextAnchor.MiddleCenter;
                centerStyle.normal.textColor = Color.white;
            }
            if (smallStyle == null)
            {
                smallStyle = new GUIStyle(GUI.skin.label);
                smallStyle.fontSize = 12;
                smallStyle.alignment = TextAnchor.MiddleLeft;
                smallStyle.normal.textColor = new Color(0.9f, 0.9f, 0.9f, 1f);
            }
            if (btnStyle == null)
            {
                btnStyle = new GUIStyle(GUI.skin.button);
                btnStyle.fontSize = 12;
                btnStyle.alignment = TextAnchor.MiddleCenter;
            }
            if (fieldStyle == null)
            {
                fieldStyle = new GUIStyle(GUI.skin.textField);
                fieldStyle.fontSize = 12;
                fieldStyle.alignment = TextAnchor.MiddleCenter;
            }
            if (winStyle == null)
            {
                winStyle = new GUIStyle(GUI.skin.window);
                winStyle.fontSize = 12;
            }
        }

        private static void Fill(Rect r, Color c)
        {
            Color old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = old;
        }

        private static void Frame(Rect r, Color c, float t)
        {
            Fill(new Rect(r.x, r.y, r.width, t), c);
            Fill(new Rect(r.x, r.yMax - t, r.width, t), c);
            Fill(new Rect(r.x, r.y, t, r.height), c);
            Fill(new Rect(r.xMax - t, r.y, t, r.height), c);
        }
    }
}
