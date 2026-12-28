using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using NetCoop.Core;
using Steamworks;
using UnityEngine;

namespace NetCoop
{
    /// <summary>局域网房间：开房、找房、加入，断线后在基地里重连。不需要 Steam 账号。</summary>
    internal static class LanRoom
    {
        public static LanFinder Finder; public static string Problem = "", Mine = ""; private static ulong id;
        /// <summary>正在用局域网通道。</summary>
        public static bool On => Net.Active && Net.Link is UdpTransport;

        /// <summary>有 Steam 名字就用，没有就用编号，不读电脑的用户名。</summary>
        private static string Name { get { try { if (SteamManager.Initialized) return SteamFriends.GetPersonaName(); } catch (InvalidOperationException) { } if (nick == null) nick = Ui.L("鸭子", "Duck") + " " + new System.Random().Next(100, 1000); return nick; } }
        private static string nick;

        public static void Create()
        {
            if (Net.Crowded) { Problem = Net.CrowdText; return; } Net.Stop(null); Search(false); Problem = ""; Return.Forget(); id = Net.NewKey();
            try { Net.Host(Lan.Host(() => new RoomInfo { Protocol = Proto.Version, Id = id, Players = Net.Mates.Count, Max = Proto.MaxPlayers, Stage = Net.Stage, Name = Net.Me?.Name ?? "" }), Name, true); }
            catch (SocketException e) { Problem = Ui.L("开不了房间，端口被占用：", "Could not open the room, the port is in use: ") + e.SocketErrorCode; Debug.LogWarning("[NetCoop] 开房失败 " + e); Net.Touch(); return; }
            if (!Net.Active) { Problem = Net.LastWord; return; } Mine = ""; System.Threading.Tasks.Task.Run(() => { try { Mine = string.Join(Ui.L(" 或 ", " or "), Lan.Cards().Take(2).Select(c => c.me.ToString())); } catch (Exception e) { Debug.LogWarning("[NetCoop] 查不到本机地址 " + e.Message); } }); Net.Log("局域网开房，端口 " + ((UdpTransport)Net.Link).Port);
        }
        public static void Join(RoomInfo r)
        {
            if (r.Protocol != Proto.Version) { Problem = Ui.Why(Refusal.Protocol, new List<string> { r.Protocol.ToString(), Proto.Version.ToString() }); return; } Join(r.At);
        }
        private static void Join(IPEndPoint at)
        {
            if (Net.Crowded) { Problem = Net.CrowdText; return; } Net.Stop(null); Search(false); Problem = ""; Return.To(() => Join(at), at.Address.ToString()); try { Net.Join(Lan.Join(at), Name); } catch (SocketException e) { Problem = Ui.L("网络打不开：", "Could not open the network: ") + e.SocketErrorCode; Debug.LogWarning("[NetCoop] 加入失败 " + e); }
        }
        /// <summary>手填地址：加进询问名单，房主回话后就出现在列表里。</summary>
        public static bool Ask(string text)
        { if (!Lan.Parse(text, out var at)) { Problem = Ui.L("地址不对，要填内网地址，例如 192.168.1.23", "That is not a local address. Example: 192.168.1.23"); return false; } Problem = Net.LastWord = ""; Search(true); if (Finder != null) Finder.Extra = at; return true; }

        /// <summary>只在房间界面打开、还没进房时找。</summary>
        public static void Search(bool on)
        {
            if (!on) { Finder?.Dispose(); Finder = null; return; } if (Finder != null || Net.Active) return;
            try { Finder = new LanFinder(); } catch (SocketException e) { Problem = Ui.L("网络打不开：", "Could not open the network: ") + e.SocketErrorCode; }
        }
        public static void Tick() { try { Finder?.Poll(); } catch (Exception e) { Debug.LogError("[NetCoop] 找房间出错: " + e); Search(false); } }
    }

    /// <summary>断线后在自己的基地里重连刚才的房主，局域网和 Steam 都用它。</summary>
    internal static class Return
    {
        private static Action go; private static bool lost; private static double next; public static string Target = "";
        public static bool Can => lost && go != null && !Net.Active && !LocalCoop.Coop.Active && !Lobby.Busy && LevelManager.Instance != null && LevelManager.Instance.IsBaseLevel;
        public static void To(Action a, string who) { go = a; Target = who; lost = false; }
        /// <summary>和房主断开了，不是自己走的。</summary>
        public static void Lost() => lost = go != null;
        public static void Go() { if (!Can || Net.Time < next) return; next = Net.Time + 2; go(); }
        public static void Forget() { lost = false; go = null; }
    }
}
