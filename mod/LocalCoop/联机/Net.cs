using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using Cysharp.Threading.Tasks;
using Duckov.Scenes;
using Duckov.UI;
using NetCoop.Core;
using UnityEngine;

namespace NetCoop
{
    /// <summary>房间里的一个人，包括自己。0 号是房主。</summary>
    internal sealed class Mate
    {
        public int Index, Peer = -1; public string Name = "?"; public bool Me, Ready, Loaded, Away; public double AwaySince; public Stage Stage; public ulong Key, Identity;
        public List<(string slot, int id)> Worn; public int Dressed; public uint Place; public ItemNode Look; public string Face; public int Held = 255; public float MaxHp = 100, Hp = 1; public Doing Doing; public Snap At; public bool HasAt; public Vector3 Aim; public readonly RemoteClock Clock = new RemoteClock();
        /// <summary>他在本机的角色：自己的是真正的主角，别人的是替身。没到场为空。</summary>
        public CharacterMainControl Duck => Me ? LocalCoop.Scope.RealMain : Body?.Duck;
        public Body Body; public bool Building; public SpeedCheck Speed = new SpeedCheck(22f, 9f); public readonly Rate Flow = new Rate(400, 900), Talk = new Rate(30, 60); public readonly Queue<double> Bad = new Queue<double>();
        public double JumpAt; public readonly Rate Jumps = new Rate(1, 5); public readonly Rate Drops = new Rate(20, 300); public readonly Rate Hits = new Rate(80, 160); public OpLedger Ops = new OpLedger(); public Color Color => Ui.PlayerColor[Index];
    }

    /// <summary>一次联机的总状态和消息分发。Active 为假时所有补丁直接放行。</summary>
    internal static partial class Net
    {
        public static bool Active, IsHost; public static ITransport Link; public static Stage Stage; public static readonly List<Mate> Mates = new List<Mate>(); public static Mate Me; public static ulong Key; public static string LastWord = "";
        public static bool IsClient => Active && !IsHost && Me != null; public static double Time => UnityEngine.Time.realtimeSinceStartupAsDouble; public static event Action Changed;
        public static readonly Writer W = new Writer(); private static uint Ms(double t) => (uint)(ulong)(t * 1000); private static double nextMove, nextLook, nextPing, joinedAt; private static byte[] lastLook; private static int lastHeld = -1; private static float lastMax;
        public static Mate Get(int index) { foreach (var m in Mates) if (m.Index == index) return m; return null; }
        private static Mate ByPeer(int peer) { foreach (var m in Mates) if (m.Peer == peer && !m.Me) return m; return null; }
        public static IEnumerable<Mate> Others => Mates.Where(m => !m.Me);
        public static void Touch() => Changed?.Invoke();
        public static void Log(string s) => Debug.Log("[NetCoop] " + s);

        // ---- 开始和结束 ----
        /// <summary>分屏加联机还没做：本机两人以上时不能联机，否则二号位的东西没人记账。</summary>
        public static bool Crowded { get { if (!LocalCoop.Coop.Active) return false; if (LevelManager.Instance != null) NotificationText.Push(CrowdText); Log("本机有多人，不能联机"); return true; } }
        public static string CrowdText => Ui.L("分屏时还不能进局域网。先回主菜单，一个人再进", "Network play takes one player per PC for now. Return to the main menu first");
        /// <param name="ask">生人要房主点头才能进。Steam 房间靠邀请，不用再问。</param>
        public static void Host(ITransport link, string name, bool ask = false)
        {
            if (Crowded || !Fits()) { link.Dispose(); return; } Stop(null); Start(link); asking = ask; IsHost = true; Me = new Mate { Index = 0, Name = Proto.Clean(name, 24), Me = true, Key = NewKey() }; Mates.Add(Me); Stage = LevelManager.Instance != null && LevelManager.Instance.IsBaseLevel ? Stage.Base : Stage.Room; Log("开房"); Touch();
        }
        public static void Join(ITransport link, string name) { if (Crowded || !Fits()) { link.Dispose(); return; } Stop(null); Start(link); IsHost = false; myName = name; joinedAt = Time; Touch(); }
        private static string myName;
        /// <summary>联机的补丁这时才挂。挂不上就不联机，说明原因。</summary>
        private static bool Fits() { if (LocalCoop.Hooks.NeedLan()) return true; LastWord = Ui.L("这个模组和现在的游戏版本对不上，不能联机。分屏不受影响", "This mod does not match the current game version, so network play is off. Split screen still works"); Touch(); return false; }
        private static void Start(ITransport link) { Link = link; Active = true; link.Connected += OnConnected; link.Disconnected += OnGone; link.Received += OnData; lastLook = null; LastWord = ""; Waiting = asking = false; Pending.Clear(); knock.Clear(); refused.Clear(); background = Application.runInBackground; Application.runInBackground = true; }
        /// <summary>切到别的窗口时也要继续收发，否则对方会以为掉线。结束后恢复原样。</summary>
        private static bool background;

        public static void Stop(string why)
        {
            if (!Active) return; Application.runInBackground = background; Pending.Clear(); bool cut = !IsHost && Travel.InTrip; var l = Link; Active = false; Link = null; if (why != null) { LastWord = why; Log("结束：" + why); if (LevelManager.Instance != null) NotificationText.Push(why); } if (cut) Journal.Settle();
            foreach (var m in Mates) if (m.Body != null) m.Body.Remove(); Mates.Clear(); Me = null; Stage = Stage.Room; Body.Clear(); Travel.Reset(); try { l.Dispose(); } catch (Exception e) { Debug.LogException(e); } Touch();
        }

        public static ulong NewKey() { var b = new byte[8]; using (var r = RandomNumberGenerator.Create()) r.GetBytes(b); return BitConverter.ToUInt64(b, 0) | 1; }

        // ---- 发送 ----
        public static void Send(Mate to, bool reliable, Writer w = null) { w = w ?? W; if (Active && to != null && to.Peer >= 0 && !to.Me) Link.Send(to.Peer, w.Buf, w.Len, reliable); }
        public static void ToHost(bool reliable, Writer w = null) { w = w ?? W; if (Active && !IsHost) Link.Send(0, w.Buf, w.Len, reliable); }
        public static void ToAll(bool reliable, Writer w = null, Mate except = null) { foreach (var m in Mates) if (!m.Me && !m.Away && m != except) Send(m, reliable, w); }
        public static Writer Begin(Msg m) => W.Clear().U8((int)m);

        // ---- 连接 ----
        private static void OnConnected(int peer) { if (IsHost) { Log("有人敲门 #" + peer); knock[peer] = Time; return; } var h = Mods.Mine(myName); var t = Journal.Ticket(); h.Key = Key != 0 ? Key : t.key; h.Raid = t.raid; W.Clear(); h.Write(W); ToHost(true); Log("已连上房主，递交资料，" + h.Mods.Count + " 个玩法模组"); }
        private static readonly Dictionary<int, double> knock = new Dictionary<int, double>();
        private static void OnGone(int peer, string why)
        {
            knock.Remove(peer); if (Pending.RemoveAll(p => p.Peer == peer) > 0) Touch(); if (!IsHost) { Travel.HostLost(why); return; } var m = ByPeer(peer); if (m == null) return; Log(m.Name + " 断开：" + why); m.Peer = -1; m.Away = true; m.AwaySince = Time; m.Ready = false; m.Loaded = false;
            NotificationText.Push(m.Name + Ui.L(" 掉线了：", " disconnected: ") + why); if (Stage != Stage.Raid) { Forget(m); return; } SendRoster();
        }
        /// <summary>这个人不会再回来：移走身体，空出位置。</summary>
        private static void Forget(Mate m) { m.Body?.Remove(); m.Body = null; Mates.Remove(m); SendRoster(); }

        private static void OnData(int peer, byte[] data)
        {
            if (data.Length == 0) return; Mate from = IsHost ? ByPeer(peer) : Get(0);
            
            try
            {
                var r = new Reader(data); var m = (Msg)r.U8();
                if (IsHost && from == null) { if (Pending.Any(p => p.Peer == peer)) return; if (m == Msg.Hello) Greet(peer, r); return; }
                if (IsHost && !from.Flow.Take(Time)) throw new BadPacket("发得太快");
                if (IsHost) FromGuest(from, m, r); else FromHost(m, r);
            }
            catch (BadPacket e) { Debug.LogWarning("[NetCoop] 坏包 " + (data.Length > 0 ? ((Msg)data[0]).ToString() : "") + "：" + e.Message); if (from != null && IsHost) { from.Bad.Enqueue(Time); while (from.Bad.Count > 0 && Time - from.Bad.Peek() > 60) from.Bad.Dequeue(); if (from.Bad.Count > 20) Link.Close(peer, "坏包太多"); } }
            catch (Exception e) { Debug.LogError("[NetCoop] 处理 " + (Msg)data[0] + " 出错: " + e); }
        }

        private static void Greet(int peer, Reader r)
        {
            var h = Hello.Read(r); knock.Remove(peer); var no = Proto.Check(h, Mods.Mine(Me.Name)); Mate back = h.Key != 0 ? Mates.FirstOrDefault(x => x.Away && x.Key == h.Key && (x.Identity == 0 || x.Identity == Link.Identity(peer))) : null;
            if (no == null && back == null) { if (Stage == Stage.Raid) no = (Refusal.Busy, new List<string>()); else if (Mates.Count >= Proto.MaxPlayers) no = (Refusal.Full, new List<string>()); }
            if (no == null && back == null && asking)
            {
                ulong who = Link.Identity(peer); if (refused.TryGetValue(who, out var until) && Time < until) { Refuse(peer, h.Name, Refusal.Banned, new List<string>()); return; } if (Pending.Count >= 4) { Refuse(peer, h.Name, Refusal.Full, new List<string>()); return; }
                Pending.Add(new Asker { Peer = peer, Hello = h, At = Time, Where = (Link as UdpTransport)?.Where(peer) ?? "" }); Begin(Msg.Wait); Link.Send(peer, W.Buf, W.Len, true); Log(h.Name + " 想加入，等房主同意"); Touch(); return;
            }
            if (no != null) { Refuse(peer, h.Name, no.Value.why, no.Value.detail); return; } Admit(peer, h, back);
        }

        // ---- 等房主同意的人 ----
        public sealed class Asker { public int Peer; public Hello Hello; public double At; public string Where; public string Name => Hello.Name; }
        public static readonly List<Asker> Pending = new List<Asker>(); private static bool asking; private static readonly Dictionary<ulong, double> refused = new Dictionary<ulong, double>();
        /// <summary>自己已经敲了门，在等房主同意。</summary>
        public static bool Waiting;
        /// <summary>对最早来的人点头或拒绝。拒绝后 15 秒内不再打扰。</summary>
        public static void Answer(bool yes)
        {
            if (!IsHost || Pending.Count == 0) return; var a = Pending[0]; Pending.RemoveAt(0);
            if (!yes) { refused[Link.Identity(a.Peer)] = Time + 15; Refuse(a.Peer, a.Name, Refusal.Banned, new List<string>()); } else if (Stage == Stage.Raid) Refuse(a.Peer, a.Name, Refusal.Busy, new List<string>()); else if (Mates.Count >= Proto.MaxPlayers) Refuse(a.Peer, a.Name, Refusal.Full, new List<string>()); else Admit(a.Peer, a.Hello, null); Touch();
        }
        private static void TickPending() { foreach (var a in Pending.ToList()) if (Stage == Stage.Raid || Time - a.At > 60) { Pending.Remove(a); Refuse(a.Peer, a.Name, Stage == Stage.Raid ? Refusal.Busy : Refusal.Banned, new List<string>()); Touch(); } }

        private static void Refuse(int peer, string name, Refusal why, List<string> detail)
        {
                Begin(Msg.Refuse).U8((int)why).Var((uint)Math.Min(30, detail.Count)); foreach (var d in detail.Take(30)) W.Str(Proto.Clean(d, 80)); Link.Send(peer, W.Buf, W.Len, true); Log("拒绝 " + name + "：" + why + " " + string.Join("，", detail)); if (why == Refusal.Mods || why == Refusal.Game || why == Refusal.Protocol) { LanRoom.Problem = Ui.L("有人没进来。", "Someone could not join. ") + Ui.Why(why, detail, string.IsNullOrEmpty(name) ? Ui.L("对方", "they") : Proto.Clean(name, 24)); Touch(); } CloseSoon(peer).Forget();
        }
        private static void Admit(int peer, Hello h, Mate back)
        {
            LanRoom.Problem = ""; var m = back; if (m == null) { int i = 1; while (Get(i) != null) i++; m = new Mate { Index = i, Key = NewKey() }; Mates.Add(m); Mates.Sort((a, b) => a.Index - b.Index); }
            m.Peer = peer; m.Away = false; m.Name = h.Name; m.Identity = Link.Identity(peer); m.Loaded = false; m.Speed.Allow(); Log(m.Name + (back != null ? " 回来了" : " 进来了") + "，" + m.Index + " 号");
            Begin(Msg.Welcome).U8(m.Index).U64(m.Key).U8((int)Stage).U32(m.Ops.Last); Send(m, true); SendRoster(); foreach (var o in Mates) { if (o != m && o.Look != null) SendLook(o, m); if (o != m && o.Worn != null) SendDress(o, m); } Travel.Greet(m);
            NotificationText.Push(m.Name + Ui.L(" 加入了", " joined"));
        }
        private static async UniTaskVoid CloseSoon(int peer) { var l = Link; await UniTask.Delay(600, true); if (l == Link && Active) l.Close(peer, "被拒绝"); }

        public static void SendRoster()
        {
            if (!Active) return; if (IsHost) { Begin(Msg.Roster).U8(Mates.Count); foreach (var m in Mates) W.U8(m.Index).Str(m.Name).U8((m.Ready ? 1 : 0) | (m.Loaded ? 2 : 0) | (m.Away ? 4 : 0)).U8((int)m.Stage).U32(m.Place); ToAll(true); } Touch();
        }
        private static void ReadRoster(Reader r)
        {
            int n = r.U8(); if (n > Proto.MaxPlayers) throw new BadPacket("人数"); var seen = new HashSet<int>();
            for (int i = 0; i < n; i++)
            {
                int k = r.U8(); if (k >= Proto.MaxPlayers || !seen.Add(k)) throw new BadPacket("玩家号"); var m = Get(k); if (m == null) { m = new Mate { Index = k, Peer = k == 0 ? 0 : -1 }; Mates.Add(m); } if (k == myIndex) { m.Me = true; Me = m; }
                m.Name = Proto.Clean(r.Str(128), 24); int f = r.U8(); m.Stage = (Stage)r.U8(); uint place = r.U32(); if (!m.Me) { m.Ready = (f & 1) != 0; m.Loaded = (f & 2) != 0; m.Away = (f & 4) != 0; m.Place = place; }
            }
            foreach (var m in Mates.Where(m => !seen.Contains(m.Index)).ToList()) { m.Body?.Remove(); Mates.Remove(m); } Mates.Sort((a, b) => a.Index - b.Index); Touch();
        }
        private static int myIndex = -1;

        public static void SetReady(bool on)
        { if (Me == null || Me.Ready == on) return; Me.Ready = on; if (IsHost) SendRoster(); else { Begin(Msg.Ready).Bool(on); ToHost(true); Touch(); } }

        /// <summary>告诉房主自己在哪。地点变了，别人就把旧身体收走。</summary>
        public static void Report(bool loaded)
        { if (Me == null) return; Me.Loaded = loaded; Me.Place = loaded ? Here() : 0; Me.Stage = Stage; if (IsHost) SendRoster(); else { Begin(Msg.LevelReady).Bool(loaded).U32(Me.Place).U8((int)Stage); ToHost(true); } }

        /// <summary>地点编号：主场景加子场景。两台机器算出来一样。</summary>
        public static uint Here()
        { var lm = LevelManager.Instance; if (lm == null) return 0; var s = lm.gameObject.scene.name + "/" + MultiSceneCore.ActiveSubSceneID; uint h = 2166136261; foreach (var c in s) h = (h ^ c) * 16777619; return h == 0 ? 1 : h; }

        // ---- 分发 ----
        private static void FromGuest(Mate m, Msg k, Reader r)
        {
            switch (k)
            {
                case Msg.Ready: m.Ready = r.Bool(); r.End(); SendRoster(); if (m.Ready && Stage == Stage.Base && m.Stage == Stage.Room) { Begin(Msg.Stage).U8((int)Stage.Base); Send(m, true); } break;
                case Msg.LevelReady: m.Loaded = r.Bool(); m.Place = r.U32(); int st = r.U8(); r.End(); if (st > 2) throw new BadPacket("阶段"); m.Stage = (Stage)st; m.HasAt = false; m.JumpAt = 0; m.Speed.Allow(); DropBody(m); SendRoster(); Travel.GuestLoaded(m); break;
                case Msg.Move: ReadMove(m, r); r.End(); break;
                case Msg.Jump: double jt = r.U32() / 1000.0; r.Pos(out var jx, out var jy, out var jz); r.End(); if (!m.Jumps.Take(Time)) { Log(m.Name + " 瞬移太频繁"); break; } m.JumpAt = jt; m.Speed.MoveTo(new Snap { X = jx, Y = jy, Z = jz }, Time); break;
                case Msg.Look: ReadLook(m, r); r.End(); SendLook(m, null); break;
                case Msg.Dress: if (!m.Talk.Take(Time)) throw new BadPacket("换装太频繁"); ReadDress(m, r); r.End(); SendDress(m, null); break;
                case Msg.Ping: Begin(Msg.Pong).U32(r.U32()).U32(Ms(Time)); Send(m, false); break;
                default: if (!Travel.FromGuest(m, k, r)) throw new BadPacket("不该由客机发送"); break;
            }
        }
        private static void FromHost(Msg k, Reader r)
        {
            if (Me == null && k != Msg.Welcome && k != Msg.Refuse && k != Msg.Wait && k != Msg.Roster) return;
            switch (k)
            {
                case Msg.Welcome: myIndex = r.U8(); Key = r.U64(); Stage = (Stage)r.U8(); World.SetOp(r.U32()); if (myIndex == 0 || myIndex >= Proto.MaxPlayers) throw new BadPacket("玩家号"); Log("进房，" + myIndex + " 号"); break;
                case Msg.Wait: r.End(); if (Me == null) { Waiting = true; joinedAt = Time + 60; Log("等房主同意"); Touch(); } break;
                case Msg.Refuse: var why = (Refusal)r.U8(); int n = r.Count(30); var d = new List<string>(); for (int i = 0; i < n; i++) d.Add(Proto.Clean(r.Str(400), 80)); var t = Ui.Why(why, d); Log("被拒绝 " + why + " " + string.Join("，", d)); Stop(t); break;
                case Msg.Roster: ReadRoster(r); if (Me != null && LevelManager.AfterInit && !Me.Loaded && !SceneLoader.IsSceneLoading) Report(true); break;
                case Msg.Stage: var s = (Stage)r.U8(); if (s == Stage.Base) { Stage = s; Travel.EnterBase(); } Touch(); break;
                case Msg.Move: int c = r.U8(); for (int i = 0; i < c; i++) { var m = Get(r.U8()); if (m == null) throw new BadPacket("玩家号"); ReadMove(m, r); } r.End(); break;
                case Msg.Look: var who = Get(r.U8()); if (who == null) throw new BadPacket("玩家号"); ReadLook(who, r); r.End(); break;
                case Msg.Dress: var one = Get(r.U8()); if (one == null) throw new BadPacket("玩家号"); ReadDress(one, r); r.End(); Touch(); break;
                case Msg.Correct: r.Pos(out var px, out var py, out var pz); r.End(); var duck = LocalCoop.Scope.RealMain; if (duck != null && Me.Loaded) { Log("被房主拉回"); duck.SetPosition(new Vector3(px, py, pz)); } break;
                case Msg.Pong: uint sent = r.U32(); Rtt = (float)(Ms(Time) - sent); break;
                default: if (!Travel.FromHost(k, r)) throw new BadPacket("不认识"); break;
            }
        }
        public static float Rtt;

        // ---- 玩家状态 ----
        private static void WriteMove(Mate m) { W.U32((uint)(ulong)(m.At.T * 1000)).U32(m.Place).Pos(m.At.X, m.At.Y, m.At.Z).Yaw(m.At.Yaw).Pos(m.Aim.x, m.Aim.y, m.Aim.z).U16((int)m.Doing).Part(m.Hp).U16(Mathf.Clamp(Mathf.RoundToInt(m.MaxHp), 1, 65535)); }
        private static void ReadMove(Mate m, Reader r)
        {
            double t = r.U32() / 1000.0; uint place = r.U32(); r.Pos(out var x, out var y, out var z); float yaw = r.Yaw(); r.Pos(out var ax, out var ay, out var az); var doing = (Doing)r.U16(); float hp = r.Part(); int max = r.U16(); if (max == 0) throw new BadPacket("血量上限");
            if (m.Me) return; var p = new Snap { T = t, X = x, Y = y, Z = z, Yaw = yaw };
            if (t < m.JumpAt) return; if (m.HasAt && t <= m.At.T) { if (m.Body != null) m.Body.Line.Stale++; return; }
            if (IsHost && !m.Speed.Accept(p, Time)) { if (Time - m.Speed.Since > 1) { Log(m.Name + " 移动过快，拉回"); m.Speed.MoveTo(m.At, Time); Begin(Msg.Correct).Pos(m.At.X, m.At.Y, m.At.Z); Send(m, true); } return; }
            m.At = p; m.HasAt = true; m.Place = place; m.Doing = doing; m.Hp = hp; m.MaxHp = max; m.Aim = new Vector3(ax, ay, az); if (m.Body == null) { m.Clock.Heard(t, Time, 0.05); return; } var b = m.Body; b.Clock.Heard(t, Time, 0.05); b.Line.Push(p); b.Now = doing; b.AimAt = m.Aim; b.SetMax(max); b.SetHealth(hp);
        }
        private static void ReadLook(Mate m, Reader r)
        { var look = ItemWire.Read(r, Gear.KnownOrBody); int held = r.U8(); var face = r.Str(6000); float max = r.F32(1e6f); if (m.Me) return; m.Look = look; m.Held = held; m.Face = face; m.MaxHp = Mathf.Max(1, max); if (m.Body != null) m.Body.Restyle(look, held); }
        private static void SendLook(Mate m, Mate only) { Begin(Msg.Look); if (IsHost) W.U8(m.Index); ItemWire.Write(W, m.Look); W.U8(m.Held).Str(m.Face ?? "").F32(m.MaxHp); if (!IsHost) ToHost(true); else if (only != null) Send(only, true); else ToAll(true, null, m); }

        // ---- 大厅里的样子：只有看得见的几件装备和脸，还没进游戏时给卡片画鸭子用 ----
        public static readonly string[] Shown = { "PrimaryWeapon", "Backpack", "Armor", "Helmat", "Headset", "FaceMask" };
        public static void ShareDress(List<(string slot, int id)> worn, string face)
        { if (Me == null) return; Me.Worn = worn.Where(w => Array.IndexOf(Shown, w.slot) >= 0).Take(Shown.Length).ToList(); Me.Face = face; SendDress(Me, null); }
        private static void SendDress(Mate m, Mate only)
        { Begin(Msg.Dress); if (IsHost) W.U8(m.Index); W.U8(m.Worn.Count); foreach (var (slot, id) in m.Worn) W.U8(Array.IndexOf(Shown, slot)).I32(id); W.Str(m.Face ?? ""); if (!IsHost) ToHost(true); else if (only != null) Send(only, true); else ToAll(true, null, m); }
        /// <summary>别人发来的编号不可信：条数有上限，查不到的跳过。</summary>
        private static void ReadDress(Mate m, Reader r)
        {
            int n = r.U8(); if (n > Shown.Length) throw new BadPacket("装备件数"); var worn = new List<(string, int)>(); for (int i = 0; i < n; i++) { int k = r.U8(), id = r.I32(); if (k >= Shown.Length) throw new BadPacket("装备栏"); if (Gear.Known(id)) worn.Add((Shown[k], id)); }
            var face = r.Str(6000); if (m.Me) return; m.Worn = worn; m.Face = face; m.Dressed++;
        }

        /// <summary>自己被传送了，先告诉房主，免得被当成超速。</summary>
        public static void Jumped(Vector3 to) { if (!IsClient || !Me.Loaded || !Travel.InTrip) return; Begin(Msg.Jump).U32(Ms(Time)).Pos(to.x, to.y, to.z); ToHost(true); nextMove = 0; }
        public static Doing Watch(CharacterMainControl c)
        {
            var d = Doing.None; if (c.movementControl.Moving) d |= Doing.Moving; if (c.Running) d |= Doing.Running; if (c.AdsValue > 0.5f) d |= Doing.Aiming; if (c.Dashing) d |= Doing.Dashing; var g = c.GetGun(); if (g != null && g.IsReloading()) d |= Doing.Reloading; if (c.Health.IsDead) d |= Doing.Dead; if (c.Swimming) d |= Doing.Swimming; if (c.CurrentAction != null && c.CurrentAction.Running) d |= Doing.Busy; return d;
        }

        public static void Tick()
        {
            if (!Active) return; try { Link.Poll(); } catch (Exception e) { Debug.LogError("[NetCoop] 通道出错: " + e); Stop(Ui.L("网络出错，联机已结束", "Network error, co-op ended")); return; }
            if (!Active) return; double now = Time;
            if (IsHost) { TickPending(); foreach (var k in knock.Where(k => now - k.Value > 5).Select(k => k.Key).ToList()) { knock.Remove(k); Link.Close(k, "没有递交资料"); } foreach (var m in Mates.Where(m => m.Away).ToList()) if (now - m.AwaySince > 10) { DropBody(m); m.HasAt = false; } }
            if (Me == null) { if (now - joinedAt > 20) { if (LevelManager.Instance != null) Return.Lost(); Stop(Ui.L("房主没有回应", "The host did not answer")); } return; }
            if (now > nextPing && !IsHost) { nextPing = now + 1; Begin(Msg.Ping).U32(Ms(now)); ToHost(false); }
            var duck = LevelManager.AfterInit ? LocalCoop.Scope.RealMain : null; Body.Sweep(); Travel.Tick();
            if (duck != null && Me.Loaded)
            {
                if (now >= nextMove)
                {
                    nextMove = now + 0.05; var p = duck.transform.position; Me.At = new Snap { T = now, X = p.x, Y = p.y, Z = p.z, Yaw = duck.modelRoot.eulerAngles.y }; Me.HasAt = true; Me.Aim = duck.GetCurrentAimPoint(); Me.Doing = Watch(duck) | extra; Me.MaxHp = duck.Health.MaxHealth; Me.Hp = Me.MaxHp > 0 ? duck.Health.CurrentHealth / Me.MaxHp : 0;
                    if (!IsHost) { Begin(Msg.Move); WriteMove(Me); ToHost(false); }
                    else foreach (var to in Mates) { if (to.Me || to.Away) continue; int n = 0; foreach (var m in Mates) if (m != to && m.HasAt && !m.Away) n++; Begin(Msg.Move).U8(n); foreach (var m in Mates) if (m != to && m.HasAt && !m.Away) { W.U8(m.Index); WriteMove(m); } Send(to, false); }
                }
                if (now >= nextLook) { nextLook = now + 0.5; ShareLook(duck); }
            }
            foreach (var m in Mates)
            {
                if (m.Me) continue; bool near = duck != null && Me.Loaded && m.Look != null && m.HasAt && m.Place == Me.Place && Me.Place != 0; if (m.Body != null && m.Body.Duck == null) m.Body = null;
                if (!near && m.Body != null) DropBody(m); else if (near && !m.Away && m.Body == null && !m.Building && !SceneLoader.IsSceneLoading) Build(m).Forget(); m.Body?.Tick(UnityEngine.Time.deltaTime);
            }
        }
        public static Doing extra = Doing.None;
        private static void DropBody(Mate m) { m.Body?.Remove(); m.Body = null; }
        private static async UniTaskVoid Build(Mate m)
        {
            m.Building = true; try { var b = await Body.ForMate(m, new Vector3(m.At.X, m.At.Y, m.At.Z), m.At.Yaw); if (b == null) return; if (!Active || !Mates.Contains(m)) { b.Remove(); return; } b.Clock = m.Clock; b.Line.Push(m.At); m.Body = b; b.SetHealth(m.Hp); Log(m.Name + " 出现在 " + b.Duck.transform.position.ToString("0.0")); World.OnMateBody(m); }
            catch (Exception e) { Debug.LogError("[NetCoop] " + m.Name + " 的身体没造出来: " + e); m.Look = null; }
            finally { m.Building = false; }
        }
        private static void ShareLook(CharacterMainControl duck)
        {
            var look = Gear.Look(duck.CharacterItem); var sig = Gear.Pack(look); int held = Body.HeldBy(duck); float max = duck.Health.MaxHealth; if (lastLook != null && held == lastHeld && Mathf.Abs(max - lastMax) < 0.5f && sig.SequenceEqual(lastLook)) return;
            lastLook = sig; lastHeld = held; lastMax = max; Me.Look = look; Me.Held = held; Me.MaxHp = max; Me.Face = LevelManager.Instance.CustomFaceManager.LoadMainCharacterSetting().DataToJson(); SendLook(Me, null);
        }
        public static void ForgetLook() => lastLook = null;
    }
}
