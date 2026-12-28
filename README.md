# Sma1lboy 的鸭科夫模组 · Sma1lboy's Duckov Mods

[中文](#中文) · [English](#english)

## 中文

我给《逃离鸭科夫》做的几个模组，这里是源码。只想玩的话直接在工坊订阅，不用自己编译。

这些是玩家自制的模组，和游戏官方无关。使用了 AI 协助制作。仓库里没有游戏文件，编译时引用你自己电脑上装的那份。

| 模组 | 能干嘛 |
|---|---|
| [多人合作](https://steamcommunity.com/sharedfiles/filedetails/?id=3864871825)（`mod/LocalCoop`） | 2 到 4 个人一起玩，一台电脑分屏，或者每人一台电脑走局域网。需要 HarmonyLib |
| [改枪台](https://steamcommunity.com/sharedfiles/filedetails/?id=3864871852)（`mod/Gunsmith`） | 鼠标指到哪个配件，枪上就先装给你看，配好了去靶场试 |
| [交易行](https://steamcommunity.com/sharedfiles/filedetails/?id=3864871882)（`mod/Market`） | 一个人玩也能定价卖东西、挑便宜的买，阵亡后一键照原样再买一套 |
| [局内悬赏](https://steamcommunity.com/sharedfiles/filedetails/?id=3864940850)（`mod/Contracts`） | 在零号区按 B 接一张悬赏，活着撤离才领钱，局内还有空投和佣兵 |
| [战术界面](https://steamcommunity.com/sharedfiles/filedetails/?id=3864943498)（`mod/TacticalLootUI`） | 从主菜单到撤离换一套界面，哪页不喜欢能单独换回原版 |
| [背包与安全箱](https://steamcommunity.com/sharedfiles/filedetails/?id=3864952186)（`mod/RaidContainers`） | 脱下背包，里面的东西跟着包走；安全箱里的东西死了也不丢。需要 HarmonyLib |
| [皮肤商城](https://steamcommunity.com/sharedfiles/filedetails/?id=3865004385)（`mod/SkinShop`） | 用游戏里的钱给四把枪抽皮肤，只换样子，不改数值。这里只带 M7 和 M14 的模型，四把齐的在工坊版里 |
| [第一人称](https://steamcommunity.com/sharedfiles/filedetails/?id=3865114483)（`mod/FirstPerson`） | 装在工坊的 FirstPersonCamera 上用：枪放低，换弹真的抽弹匣，手换成手套 |
| [收藏室](https://steamcommunity.com/sharedfiles/filedetails/?id=3865022953)（`mod/Trophy`） | 基地里一间能走进去的屋子，挂皮肤枪、摆第一次带出来的稀有东西 |

`mod/Motion` 是所有界面共用的动效，`mod/共用` 是几个模组都要用的代码和声音，它们不是单独的模组。

### 怎么编译

要在 Windows 上，装好游戏和 [.NET SDK](https://dotnet.microsoft.com/download) 10。编译 `LocalCoop` 和 `RaidContainers` 还要先在工坊订阅 [HarmonyLib](https://steamcommunity.com/sharedfiles/filedetails/?id=3589088839)。

```
dotnet build -c Release mod/Gunsmith
```

游戏不在 Steam 默认位置时，加上游戏目录：

```
dotnet build -c Release mod/Gunsmith -p:GamePath="D:\Games\Escape from Duckov"
```

编好的模组在 `dist/Gunsmith`。把整个文件夹拷到游戏目录的 `Duckov_Data\Mods` 里，再到游戏的模组页启用。同一个模组不要和工坊版一起开。

不开游戏就能跑的规则测试：

```
dotnet run --project mod/Gunsmith/tests/规则
dotnet run --project mod/Trophy/tests/规则
dotnet run --project tests/皮肤规则
dotnet run --project tests/搜索规则
dotnet run --project tests/联机核心
```

### 怎么提 bug

在这里开 issue，或者在工坊页面留言。请写上：

- 哪个模组，什么版本，游戏是什么版本
- 做了什么，看到了什么，每次都会出现还是偶尔
- 同时开着哪些别的模组
- 日志 `%USERPROFILE%\AppData\LocalLow\TeamSoda\Duckov\Player.log`。里面可能有你的 Windows 用户名，发之前先看一眼

### 许可证

代码用 [MIT](LICENSE)，只有 `mod/FirstPerson` 用 [GPL-3.0](mod/FirstPerson/LICENSE)。模型、贴图和声音单独列在 [LICENSE-ASSETS.md](LICENSE-ASSETS.md)，用到的字体在 [THIRD-PARTY.md](THIRD-PARTY.md)。

## English

Source code for the mods I made for Escape from Duckov. If you just want to play, subscribe on the Workshop. You don't need to build anything.

These are fan-made mods and are not affiliated with the game's developer or publisher. They were made with AI assistance. No game files are included here; the build uses the copy installed on your PC.

| Mod | What it does |
|---|---|
| [Co-op](https://steamcommunity.com/sharedfiles/filedetails/?id=3864871825) (`mod/LocalCoop`) | 2 to 4 players, in split screen on one PC or with one PC each over your local network. Needs HarmonyLib |
| [Gunsmith](https://steamcommunity.com/sharedfiles/filedetails/?id=3864871852) (`mod/Gunsmith`) | Point at a part to see it on your gun, then try the build on the range |
| [Trading Post](https://steamcommunity.com/sharedfiles/filedetails/?id=3864871882) (`mod/Market`) | A flea market for single player. Set your prices, find bargains and buy the same loadout again after you die |
| [Bounties](https://steamcommunity.com/sharedfiles/filedetails/?id=3864940850) (`mod/Contracts`) | Press B in Ground Zero to take a bounty. You are paid only if you get out alive. Adds airdrops and merc squads too |
| [Tactical UI](https://steamcommunity.com/sharedfiles/filedetails/?id=3864943498) (`mod/TacticalLootUI`) | A new look from the main menu to extraction. Any page can go back to vanilla |
| [Backpack & Safe Box](https://steamcommunity.com/sharedfiles/filedetails/?id=3864952186) (`mod/RaidContainers`) | Take off your pack and everything goes with it. Items in the safe box survive death. Needs HarmonyLib |
| [Skin Shop](https://steamcommunity.com/sharedfiles/filedetails/?id=3865004385) (`mod/SkinShop`) | Draw skins for four guns with in-game cash. Looks only, no stat changes. Only the M7 and M14 models are here; the Workshop version has all four guns |
| [First Person](https://steamcommunity.com/sharedfiles/filedetails/?id=3865114483) (`mod/FirstPerson`) | Add-on for FirstPersonCamera: a lower gun, real magazine reloads and gloves |
| [Trophy Room](https://steamcommunity.com/sharedfiles/filedetails/?id=3865022953) (`mod/Trophy`) | A room in your base for your skinned guns and the rare items you brought out first |

`mod/Motion` holds the UI animation code every mod uses. `mod/共用` holds code and sounds shared by several mods. Neither is a mod on its own. Most comments are in Chinese.

### Building

You need Windows, the game and the [.NET SDK](https://dotnet.microsoft.com/download) 10. `LocalCoop` and `RaidContainers` also need [HarmonyLib](https://steamcommunity.com/sharedfiles/filedetails/?id=3589088839) from the Workshop.

```
dotnet build -c Release mod/Gunsmith
```

If the game is not in Steam's default folder, pass its location:

```
dotnet build -c Release mod/Gunsmith -p:GamePath="D:\Games\Escape from Duckov"
```

The mod ends up in `dist/Gunsmith`. Copy that folder into `Duckov_Data\Mods` in the game folder and turn it on in the game's mod page. Don't run it alongside the Workshop version of the same mod.

The rule tests listed in the Chinese section run without the game.

### Reporting bugs

Open an issue here or leave a comment on the Workshop page. Please include:

- which mod, its version and the game version
- what you did, what you saw, and whether it happens every time
- which other mods were on
- the log at `%USERPROFILE%\AppData\LocalLow\TeamSoda\Duckov\Player.log`. It may contain your Windows user name, so check it before posting

### License

Code is under [MIT](LICENSE) (except `mod/FirstPerson`, which is [GPL-3.0](mod/FirstPerson/LICENSE)). Models, textures and sounds are covered separately in [LICENSE-ASSETS.md](LICENSE-ASSETS.md). Fonts are listed in [THIRD-PARTY.md](THIRD-PARTY.md).
