using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Duckov.Economy;
using Duckov.UI;
using ItemStatsSystem;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TacticalLootUI
{
    /// <summary>制作页的一行：能做的就是普通底色；做不了的字变暗，右边小红字写缺什么。原版是整行绿、整行红。</summary>
    internal class CraftRow : MonoBehaviour
    {
        private static readonly FieldInfo good = F("normalColor"), poor = F("normalInsufficientColor"), face = F("background"), label = F("nameText"), icon = F("icon"); private static FieldInfo F(string n) => typeof(CraftView_ListEntry).GetField(n, BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly Color Can = new Color(1, 1, 1, 0.022f), Cannot = new Color(1, 1, 1, 0.007f), Short = new Color(1f, 0.5f, 0.44f);
        private CraftView_ListEntry entry; private TextMeshProUGUI text, lack; private Image pic; private bool dirty = true; private float next; private string shown;

        private void Awake()
        {
            entry = GetComponent<CraftView_ListEntry>(); if (good == null || poor == null || face == null || label == null) { enabled = false; return; } good.SetValue(entry, Can); poor.SetValue(entry, Cannot); text = label.GetValue(entry) as TextMeshProUGUI; pic = icon?.GetValue(entry) as Image; if (text == null) { enabled = false; return; }
            lack = Ui.Label("lack", transform, "", 25, Short, TextAlignmentOptions.Right); lack.overflowMode = TextOverflowModes.Ellipsis; var r = lack.rectTransform; r.anchorMin = new Vector2(1, 0); r.anchorMax = Vector2.one; r.pivot = new Vector2(1, 0.5f); r.anchoredPosition = new Vector2(-22, 0); r.sizeDelta = new Vector2(300, 0);
        }
        private void OnEnable() { ItemUtilities.OnPlayerItemOperation += Stale; dirty = true; } private void OnDisable() => ItemUtilities.OnPlayerItemOperation -= Stale; private void Stale() => dirty = true;
        private void LateUpdate()
        {
            if (entry.Master == null || !dirty && Time.unscaledTime < next) return; dirty = false; next = Time.unscaledTime + 1.5f + (GetInstanceID() & 15) * 0.05f; var c = entry.Formula.cost; bool ok = c.Enough; var g = face.GetValue(entry) as Image; if (g != null) g.color = ok ? Can : Cannot; text.color = ok ? Color.white : new Color(0.5f, 0.56f, 0.58f); if (pic != null) pic.color = ok ? Color.white : new Color(1, 1, 1, 0.42f);
            string s = ok ? "" : Missing(c); if (s != shown) { shown = s; lack.text = s; } var row = (RectTransform)transform; float used = row.InverseTransformPoint(text.rectTransform.TransformPoint(new Vector3(text.rectTransform.rect.xMax, 0))).x - row.rect.xMin, room = row.rect.width - used - 40; lack.enabled = room > 90; if (Mathf.Abs(lack.rectTransform.sizeDelta.x - room) > 1) lack.rectTransform.sizeDelta = new Vector2(Mathf.Max(0, room), 0);
        }
        private static string Missing(Cost c)
        {
            var l = new List<string>(); if (c.items != null) foreach (var i in c.items) { long have = ItemUtilities.GetItemCount(i.id); if (have < i.amount) l.Add(ItemAssetsCollection.GetMetaData(i.id).DisplayName + (i.amount - have > 1 ? " ×" + (i.amount - have) : "")); } if (c.money > 0 && !new Cost(c.money).Enough) l.Add(Ui.L("钱", "money")); if (l.Count == 0) return "";
            return Ui.L("缺 ", "Need ") + l[0] + (l.Count > 1 ? Ui.L($" 等 {l.Count} 样", $" +{l.Count - 1}") : "");
        }
    }

    /// <summary>「制作」按钮：字放大；能做是绿底深字，不能做是暗底暗字。颜色由原版切换，这里换掉它用的两个颜色，字跟着变。</summary>
    internal class CraftGo : MonoBehaviour
    {
        private Image face; private TextMeshProUGUI text; private Color seen; private static readonly Color Off = new Color(1, 1, 1, 0.03f);
        public static void On(CraftView v)
        {
            object Get(string n) => typeof(CraftView).GetField(n, BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(v); void Set(string n, Color c) => typeof(CraftView).GetField(n, BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(v, c); var b = Get("craftButton") as Button; var im = Get("buttonImage") as Image; if (b == null || im == null || b.GetComponent<CraftGo>() != null) return; Set("crafableColor", Ui.Green); Set("notCraftableColor", Off); im.color = Off; var t = b.GetComponentsInChildren<TextMeshProUGUI>(true).FirstOrDefault(x => x.name.StartsWith("Text")); if (t == null) return;
            t.enableAutoSizing = false; t.fontSize = 42; t.fontStyle = FontStyles.Bold; t.enableWordWrapping = false; t.overflowMode = TextOverflowModes.Overflow; t.alignment = TextAlignmentOptions.Center; var g = b.gameObject.AddComponent<CraftGo>(); g.face = im; g.text = t; g.seen = Color.magenta;
        }
        private void LateUpdate() { if (face == null || face.color == seen) return; seen = face.color; text.color = seen.a > 0.5f ? new Color(0.02f, 0.09f, 0.07f) : new Color(0.5f, 0.56f, 0.58f); }
    }
}
