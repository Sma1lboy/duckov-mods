using System;
using System.Reflection;
using SodaCraft.Localizations;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FirstPerson
{
    /// <summary>
    /// 在画面右上角原版「操作说明 O」展开的按键列表里加一行「切换第一人称」，
    /// 显示 FirstPersonCamera 实际绑定的快捷键（默认 F5，改键后自动跟着变），中英跟随语言切换。
    /// 直接复制同列表里已有的原版行并剥离条件/绑定脚本，外观、字体、按键胶囊和别的行完全一致；装没装战术界面都生效。
    /// 模组停用时立即移除这一行。
    /// </summary>
    internal class ControlHint : MonoBehaviour
    {
        internal DefaultView DefaultView;

        const string RowName = "FirstPerson_ToggleHint";
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        static readonly FieldInfo fTextContainer = typeof(InputIndicator).GetField("textContainer", Any);
        static readonly FieldInfo fText = typeof(InputIndicator).GetField("text", Any);
        static readonly FieldInfo fIcon = typeof(InputIndicator).GetField("icon", Any);
        static readonly FieldInfo fLocTmp = typeof(TextLocalizor).GetField("tmpText", Any);
        static readonly FieldInfo fLocText = typeof(TextLocalizor).GetField("text", Any);

        IndicatorHUD hud;
        GameObject row;
        TMP_Text labelTmp, keyTmp;
        Text labelUi;
        float nextScan, nextKey;
        string lastKeyText;

        static string L(string zh, string en) =>
            LocalizationManager.CurrentLanguage == SystemLanguage.ChineseSimplified ||
            LocalizationManager.CurrentLanguage == SystemLanguage.ChineseTraditional ? zh : en;

        void OnEnable()
        {
            LocalizationManager.OnSetLanguage += OnLanguage;
        }

        void OnDisable()
        {
            LocalizationManager.OnSetLanguage -= OnLanguage;
            RemoveRow();
            hud = null;
        }

        void OnLanguage(SystemLanguage _) => RefreshLabel();

        void LateUpdate()
        {
            if (row == null || hud == null || !hud.gameObject.activeInHierarchy)
            {
                if (row != null && (hud == null || !hud.gameObject.activeInHierarchy))
                {
                    RemoveRow();
                    hud = null;
                }
                if (Time.unscaledTime < nextScan) return;
                nextScan = Time.unscaledTime + 0.4f;
                TryAttach();
                return;
            }

            if (Time.unscaledTime >= nextKey)
            {
                nextKey = Time.unscaledTime + 0.35f;
                RefreshKey(false);
            }
        }


        static void ActivateChain(Transform leaf, Transform stopAt)
        {
            for (var p = leaf; p != null; p = p.parent)
            {
                p.gameObject.SetActive(true);
                if (p == stopAt) break;
            }
        }

        static bool IsPhotoModeHud(IndicatorHUD h)
        {
            for (var p = h.transform; p != null; p = p.parent)
                if (p.name.IndexOf("Photo", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        void TryAttach()
        {
            // 场景里存在多个 IndicatorHUD（例如拍照模式的未激活 HUD），只挂在当前激活的常驻操作说明 HUD 上
            IndicatorHUD found = null;
            foreach (var h in FindObjectsOfType<IndicatorHUD>(false))
            {
                if (h == null || !h.gameObject.activeInHierarchy || h.toggleParent == null) continue;
                if (IsPhotoModeHud(h)) continue;
                found = h;
                break;
            }
            if (found == null) return;
            var root = found.toggleParent.transform;

            // 在操作说明里找一行常驻显示的键鼠原版条目（优先靠后的行如拍照模式，避开基地隐藏的 mapIndicator 和手柄/触屏分组）
            InputIndicator sample = null;
            Transform chosenTemplate = null;
            foreach (var ind in root.GetComponentsInChildren<InputIndicator>(true))
            {
                if (found.mapIndicator != null && ind.transform.IsChildOf(found.mapIndicator.transform)) continue;
                bool ok = true;
                for (var p = ind.transform; p != null && p != root; p = p.parent)
                {
                    if (!p.gameObject.activeSelf) { ok = false; break; }
                    string pn = p.name;
                    if (pn.IndexOf("Gamepad", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        pn.IndexOf("Touch", StringComparison.OrdinalIgnoreCase) >= 0)
                    { ok = false; break; }
                }
                if (!ok) continue;

                Transform rowRoot = ind.transform;
                while (rowRoot.parent != null && rowRoot.parent != root && rowRoot.parent.GetComponent<VerticalLayoutGroup>() == null)
                    rowRoot = rowRoot.parent;
                if (!rowRoot.gameObject.activeSelf) continue;
                if (found.mapIndicator != null && rowRoot.gameObject == found.mapIndicator) continue;
                if (rowRoot.name.IndexOf("Map", StringComparison.OrdinalIgnoreCase) >= 0) continue;

                sample = ind;
                chosenTemplate = rowRoot;
            }
            if (sample == null || chosenTemplate == null) return;

            var listParent = chosenTemplate.parent ?? root;
            var existing = listParent.Find(RowName);
            if (existing != null) Destroy(existing.gameObject);

            // 先放进未激活临时盒子里克隆，拆掉所有原版逻辑脚本（绑定/本地化/条件显隐），只保留 UI 排版与渲染组件
            var box = new GameObject("FP_HintBox");
            box.SetActive(false);
            box.transform.SetParent(listParent, false);

            var clone = Instantiate(chosenTemplate.gameObject, box.transform);
            clone.name = RowName;

            var clonedInd = clone.GetComponentInChildren<InputIndicator>(true);
            TMP_Text foundKeyTmp = null;
            GameObject keyContainer = null;
            Image keyIcon = null;
            if (clonedInd != null)
            {
                keyContainer = fTextContainer?.GetValue(clonedInd) as GameObject;
                keyIcon = fIcon?.GetValue(clonedInd) as Image;
                foundKeyTmp = fText?.GetValue(clonedInd) as TextMeshProUGUI;
            }

            TMP_Text foundLabelTmp = null;
            Text foundLabelUi = null;
            foreach (var loc in clone.GetComponentsInChildren<TextLocalizor>(true))
            {
                var t1 = fLocTmp?.GetValue(loc) as TMP_Text;
                var t2 = fLocText?.GetValue(loc) as Text;
                if (t1 != null && t1 != foundKeyTmp && foundLabelTmp == null) foundLabelTmp = t1;
                if (t2 != null && foundLabelUi == null) foundLabelUi = t2;
            }
            if (foundLabelTmp == null)
            {
                foreach (var t in clone.GetComponentsInChildren<TMP_Text>(true))
                    if (t != foundKeyTmp) { foundLabelTmp = t; break; }
            }

            // 只拆掉按键绑定、本地化与条件显隐脚本，完整保留 ProceduralImage 的圆角修饰器（UniformModifier 等）
            foreach (var mb in clone.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (mb == null) continue;
                string tn = mb.GetType().Name;
                if (mb is InputIndicator || mb is TextLocalizor || tn.StartsWith("SetActiveBy", StringComparison.Ordinal))
                    DestroyImmediate(mb);
            }

            if (keyIcon != null) keyIcon.gameObject.SetActive(false);
            if (keyContainer != null) ActivateChain(keyContainer.transform, clone.transform);
            if (foundKeyTmp != null) ActivateChain(foundKeyTmp.transform, clone.transform);
            if (foundLabelTmp != null) ActivateChain(foundLabelTmp.transform, clone.transform);
            if (foundLabelUi != null) ActivateChain(foundLabelUi.transform, clone.transform);
            foreach (var cg in clone.GetComponentsInChildren<CanvasGroup>(true)) cg.alpha = 1f;

            clone.transform.SetParent(listParent, false);
            clone.transform.SetAsLastSibling();
            clone.SetActive(true);
            Destroy(box);

            hud = found;
            row = clone;
            labelTmp = foundLabelTmp;
            labelUi = foundLabelUi;
            keyTmp = foundKeyTmp;
            lastKeyText = null;

            RefreshLabel();
            RefreshKey(true);
            LayoutRebuilder.MarkLayoutForRebuild(listParent as RectTransform);
            Debug.Log("[FirstPerson] 操作说明已加行：" + found.name + "/" + listParent.name + "/" + clone.name
                + " (from=" + chosenTemplate.name
                + ", label=" + (labelTmp != null ? labelTmp.name : "null")
                + ", key=" + (keyTmp != null ? keyTmp.name : "null") + ")");
        }

        void RefreshLabel()
        {
            string text = L("切换第一人称", "Toggle First Person");
            if (labelTmp != null) labelTmp.text = text;
            if (labelUi != null) labelUi.text = text;
        }

        void RefreshKey(bool force)
        {
            if (keyTmp == null) return;
            var code = DefaultView != null ? DefaultView.GetToggleKey() : KeyCode.F5;
            string s = ViewGuard.FormatKey(code.ToString());
            if (!force && s == lastKeyText) return;
            lastKeyText = s;
            keyTmp.text = s;
        }

        void RemoveRow()
        {
            if (row != null)
            {
                var parent = row.transform.parent as RectTransform;
                Destroy(row);
                row = null;
                if (parent != null) LayoutRebuilder.MarkLayoutForRebuild(parent);
            }
            labelTmp = null;
            labelUi = null;
            keyTmp = null;
            lastKeyText = null;
        }
    }
}
