using System;
using System.Runtime.InteropServices;
using NetCoop.Core;
using Steamworks;
using UnityEngine;

namespace NetCoop
{
    /// <summary>
    /// Steam 收发：SteamNetworkingMessages，走 Valve 中继，不用填 IP、不用开端口，对方看不到你的地址。
    /// 只和同一个房间的成员说话。连接、重连和超时都在 SessionTransport 里。
    /// </summary>
    internal sealed class SteamPipe : IPipe
    {
        private const int Channel = 7; private readonly CSteamID lobby, host; private readonly bool isHost; private readonly Callback<SteamNetworkingMessagesSessionRequest_t> onRequest; private readonly Callback<SteamNetworkingMessagesSessionFailed_t> onFail; private readonly Callback<LobbyChatUpdate_t> onLobby; private readonly IntPtr[] batch = new IntPtr[64]; private int have, at; private IntPtr buf = Marshal.AllocHGlobal(Limits.Reliable + 16);
        public event Action<ulong, string> Lost;

        public static SessionTransport Open(CSteamID lobby, CSteamID host) => new SessionTransport(new SteamPipe(lobby, host), host == SteamUser.GetSteamID(), host.m_SteamID, Net.NewKey(), () => Net.Time);
        private SteamPipe(CSteamID lobby, CSteamID host)
        {
            this.lobby = lobby; this.host = host; isHost = host == SteamUser.GetSteamID(); SteamNetworkingUtils.InitRelayNetworkAccess();
            onRequest = Callback<SteamNetworkingMessagesSessionRequest_t>.Create(r => { var id = r.m_identityRemote; if (Allowed(id.GetSteamID64())) SteamNetworkingMessages.AcceptSessionWithUser(ref id); else Net.Log("不是房间成员，拒绝连接"); });
            onFail = Callback<SteamNetworkingMessagesSessionFailed_t>.Create(f => { Net.Log("Steam 会话失败 " + f.m_info.m_eEndReason + " " + f.m_info.m_szEndDebug); Lost?.Invoke(f.m_info.m_identityRemote.GetSteamID64(), Ui.L("Steam 连接中断", "Steam connection failed") + " (" + f.m_info.m_eEndReason + ")"); });
            onLobby = Callback<LobbyChatUpdate_t>.Create(u => { if (u.m_ulSteamIDLobby == lobby.m_SteamID && (u.m_rgfChatMemberStateChange & (uint)EChatMemberStateChange.k_EChatMemberStateChangeEntered) == 0) Lost?.Invoke(u.m_ulSteamIDUserChanged, Ui.L("离开了房间", "left the room")); });
        }
        public bool Allowed(ulong u) { if (!isHost) return u == host.m_SteamID; int n = SteamMatchmaking.GetNumLobbyMembers(lobby); for (int i = 0; i < n; i++) if (SteamMatchmaking.GetLobbyMemberByIndex(lobby, i).m_SteamID == u) return true; return false; }
        private static SteamNetworkingIdentity Who(ulong u) { var i = new SteamNetworkingIdentity(); i.SetSteamID64(u); return i; }
        public bool Send(ulong to, byte[] data, int len, bool reliable)
        { var id = Who(to); Marshal.Copy(data, 0, buf, len); var r = SteamNetworkingMessages.SendMessageToUser(ref id, buf, (uint)len, reliable ? Constants.k_nSteamNetworkingSend_ReliableNoNagle : Constants.k_nSteamNetworkingSend_UnreliableNoNagle, Channel); if (r != EResult.k_EResultOK && reliable) Net.Log("Steam 发送失败 " + r); return r == EResult.k_EResultOK; }
        public bool Next(out ulong from, out byte[] data)
        {
            from = 0; data = null; if (at >= have) { at = 0; have = SteamNetworkingMessages.ReceiveMessagesOnChannel(Channel, batch, batch.Length); if (have <= 0) return false; } var p = batch[at++];
            try { var m = SteamNetworkingMessage_t.FromIntPtr(p); from = m.m_identityPeer.GetSteamID64(); if (m.m_cbSize >= 1 && m.m_cbSize <= Limits.Reliable + 1) { data = new byte[m.m_cbSize]; Marshal.Copy(m.m_pData, data, 0, data.Length); } } finally { SteamNetworkingMessage_t.Release(p); } return true;
        }
        public void Forget(ulong u) { var id = Who(u); SteamNetworkingMessages.CloseChannelWithUser(ref id, Channel); }
        public LinkStats Stats(ulong u) { var id = Who(u); SteamNetworkingMessages.GetSessionConnectionInfo(ref id, out _, out var q); return new LinkStats { RttMs = Mathf.Max(0, q.m_nPing), Loss = q.m_flConnectionQualityLocal >= 0 ? 1 - q.m_flConnectionQualityLocal : 0, Waiting = q.m_cbPendingReliable }; }
        public void Dispose() { for (; at < have; at++) SteamNetworkingMessage_t.Release(batch[at]); onRequest.Dispose(); onFail.Dispose(); onLobby.Dispose(); Marshal.FreeHGlobal(buf); buf = IntPtr.Zero; Lobby.Left(lobby); }
    }

    /// <summary>Steam 好友房间：创建、邀请、接受邀请。</summary>
    internal static class Lobby
    {
        public static CSteamID Now = CSteamID.Nil; public static bool Busy; public static string Problem = ""; private static CallResult<LobbyCreated_t> made; private static CallResult<LobbyEnter_t> entered; private static Callback<GameLobbyJoinRequested_t> asked; private static CSteamID waiting = CSteamID.Nil; private static bool started; private const string Tag = "netcoop";
        /// <summary>Steam 联机从没实测过，这一版藏起来：没有按钮，不登记邀请回调，也不看启动参数里的邀请。</summary>
        public static readonly bool Offered = false;
        public static bool Ready => Offered && SteamManager.Initialized; public static bool HasInvite => waiting != CSteamID.Nil;

        /// <summary>等 Steam 就绪后登记邀请回调，并处理「从邀请启动游戏」。</summary>
        public static void Tick()
        {
            if (!started) { if (!Ready) return; started = true; asked = Callback<GameLobbyJoinRequested_t>.Create(r => { Net.Log("收到 Steam 邀请"); waiting = r.m_steamIDLobby; }); var a = Environment.GetCommandLineArgs(); for (int i = 0; i + 1 < a.Length; i++) if (a[i] == "+connect_lobby" && ulong.TryParse(a[i + 1], out var id)) waiting = new CSteamID(id); }
            if (waiting == CSteamID.Nil || Busy || SceneLoader.IsSceneLoading) return; bool menu = LevelManager.Instance == null; if (menu && !Room.MenuReady) return;
            if (!menu && !(LevelManager.Instance.IsBaseLevel && LevelManager.AfterInit)) { if (Time.unscaledTime > nag) { nag = Time.unscaledTime + 20; Duckov.UI.NotificationText.Push(Ui.L("回到基地后会自动接受联机邀请", "The co-op invite will be accepted once you are back at base")); } return; } var to = waiting; waiting = CSteamID.Nil; Join(to);
        }
        private static float nag;

        public static void Create()
        {
            if (!Ready || Busy) return; if (Net.Crowded) { Problem = Net.CrowdText; return; } Net.Stop(null); Busy = true; Problem = ""; made = CallResult<LobbyCreated_t>.Create((r, fail) =>
            {
                Busy = false; if (fail || r.m_eResult != EResult.k_EResultOK) { Problem = Ui.L("Steam 没能创建房间：", "Steam could not create the room: ") + (fail ? "I/O" : r.m_eResult.ToString()); Net.Touch(); return; }
                Now = new CSteamID(r.m_ulSteamIDLobby); var me = SteamUser.GetSteamID(); SteamMatchmaking.SetLobbyData(Now, Tag, Proto.Version.ToString()); SteamMatchmaking.SetLobbyData(Now, "host", me.m_SteamID.ToString()); SteamFriends.SetRichPresence("connect", "+connect_lobby " + Now.m_SteamID); Net.Host(SteamPipe.Open(Now, me), SteamFriends.GetPersonaName());
            }); made.Set(SteamMatchmaking.CreateLobby(ELobbyType.k_ELobbyTypeFriendsOnly, Proto.MaxPlayers)); Net.Touch();
        }
        public static void Invite() { if (Now != CSteamID.Nil) SteamFriends.ActivateGameOverlayInviteDialog(Now); }

        private static void Join(CSteamID id)
        {
            if (Mods.Clash) { Room.Open(); if (LevelManager.Instance != null) Duckov.UI.NotificationText.Push(Mods.ClashText); return; }
            if (Net.Crowded) return; Net.Stop(null); Return.Forget(); Busy = true; Problem = ""; Room.Open(); entered = CallResult<LobbyEnter_t>.Create((r, fail) =>
            {
                Busy = false; if (fail || r.m_EChatRoomEnterResponse != (uint)EChatRoomEnterResponse.k_EChatRoomEnterResponseSuccess) { Problem = Ui.L("进不了房间，可能已经关闭或满员", "Could not enter the room. It may be closed or full"); if (LevelManager.Instance != null) Duckov.UI.NotificationText.Push(Problem); Net.Touch(); return; }
                var l = new CSteamID(r.m_ulSteamIDLobby); if (!ulong.TryParse(SteamMatchmaking.GetLobbyData(l, "host"), out var h) || SteamMatchmaking.GetLobbyData(l, Tag) == "") { SteamMatchmaking.LeaveLobby(l); Problem = Ui.L("这不是本模组的房间", "This room was not made by this mod"); Net.Touch(); return; }
                Now = l; SteamFriends.SetRichPresence("connect", "+connect_lobby " + l.m_SteamID); Return.To(() => Join(id), SteamFriends.GetFriendPersonaName(new CSteamID(h))); Net.Join(SteamPipe.Open(l, new CSteamID(h)), SteamFriends.GetPersonaName());
            }); entered.Set(SteamMatchmaking.JoinLobby(id)); Net.Touch();
        }
        /// <summary>通道关闭时离开房间。</summary>
        public static void Left(CSteamID id) { if (id == CSteamID.Nil) return; SteamMatchmaking.LeaveLobby(id); if (Now == id) { Now = CSteamID.Nil; SteamFriends.SetRichPresence("connect", ""); } }
        public static void Shutdown() { asked?.Dispose(); asked = null; started = false; }
    }
}
