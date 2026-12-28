# 第三方内容 · Third-party content

## 字体 Fonts

仓库里没有字体文件。下面两种字体的字形出现在模型或贴图里，都是 SIL Open Font License 1.1，全文见 [licenses/OFL-1.1.txt](licenses/OFL-1.1.txt)。

No font files are included. Glyphs from these fonts appear in models or textures. All are under the SIL Open Font License 1.1, see [licenses/OFL-1.1.txt](licenses/OFL-1.1.txt).

| 字体 Font | 版权 Copyright | 用在哪 Used in |
|---|---|---|
| Noto Sans CJK / Noto Sans SC | (c) 2014-2021 Adobe (http://www.adobe.com/), with Reserved Font Name 'Source'. | `mod/SkinShop/模型/`、`mod/SkinShop/改装台/bench.set` |
| Saira | Copyright 2020 The Saira Project Authors (https://github.com/Omnibus-Type/Saira) | `mod/SkinShop/改装台/bench.set` |

枪身上的几处英文刻字（`mod/SkinShop/模型/`）用的是 Blender 内置的默认字体，模型里只有刻字的形状。

A few engraved words on the guns (`mod/SkinShop/模型/`) use Blender's built-in default font. The models contain only the shapes of those words.

要重做改装台的贴图，把 `NotoBlack.ttf`（Noto Sans SC）和 `SairaBold.ttf`（Saira）放进一个文件夹，用环境变量 `FONTS` 指过去。

To rebuild the workbench textures, put `NotoBlack.ttf` (Noto Sans SC) and `SairaBold.ttf` (Saira) in a folder and point the `FONTS` environment variable at it.

## 编译时引用 Referenced at build time

不在仓库里 Not included:

- 《逃离鸭科夫》的程序集，来自你自己安装的游戏 Escape from Duckov assemblies, from your own installed copy
- [Harmony](https://github.com/pardeike/Harmony)（MIT），来自工坊的 HarmonyLib from the HarmonyLib Workshop item
