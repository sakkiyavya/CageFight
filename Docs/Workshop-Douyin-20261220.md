# CageFight 工坊与抖音上线核验

本轮在 46210d1e 和开始时已有的 39 项工作区改动上增量修改。证据目录为 `D:\CF-Workshop-46210d1e-local\Logs`。导出和 PlayMode 分用两个副本，测试使用独立公司名和产品名。没有进入原工程的 PlayMode，没有写入真实存档，也没有上传、发布、变更后台或删除旧包。

## 工坊

- 入口沿用 `MenuLessons`。普通第 1 关首通后，沿用招募、宝箱等提示的顺序。金条够且尚未做过兵营教学时先教兵营，之后指向左侧增益页签和具体升级按钮。金条不足不阻挡增益教学。第 8 关已通或已跳过引导时不再提示。工坊页签本身没有额外通关锁，战斗内建造黑暗兵营的大本营等级限制与此独立。
- 两种增益均为 0 级才提示。读 `WorkshopPrices` 的实价，选可操作且买得起的较便宜项，同价优先攻击，手动升防御也算完成。两项均不可负担时收起。取消或退出后可再进，成功后读存档等级即可判断，无需新增存档字段。当前两项从 0 到 1 均免费，之后从 1 到 2 分别为 35、30 钻石。战斗注入最低 1 级，见 `BuildingPlace`、`PlayerLoadoutSpawner`，首升不承诺额外战力。
- 提示不触发交易。原确认框继续调用 `UserGlobalInfo.TryWorkshopUpgrade`，核对存档实例、价格、原等级和余额后才扣款并升级。没有奖励补发或免费绕过。
- 点项目图案、等级或标题打开原气泡，购买按钮独立。两页均可点总等级。原增益雕像说明保留。

| 项目 | 运行时依据 |
| --- | --- |
| 兵营和黑暗兵营 | `BuildingPlace` 将各自等级赋给对应建筑，`BuildUP.ApplyLevel` 缩放建筑生命，`BuildingTraining` 让所训士兵继承该等级，`GameObjectProperty.ApplyLevelScale` 缩放生命、攻击及已有魔攻。与局内解锁兵种、训练速度分开 |
| 哨塔 | `BuildUP.ResolveBuildingScaleLevel` 取哨塔等级，生命、攻击按等级缩放，`BuildingTowerAI` 使用该攻击值 |
| 工程师武器 | `EngineerWeaponEquipment.DamageBonusPercent` 每级加 10 个百分点，按 1 级基准累加，不按上一级伤害复乘 |
| 总等级 | `LevelScale.TotalLevel` 取三建筑最低值，至少 1。工程师经 `PlayerLoadoutSpawner`、`EngineerController` 缩放生命上限，直接伤害经 `EngineerSpellCaster`、`ScaleDamageByTotalLevel` 缩放。武器与增益等级不参与，也未宣称提高控制时间、治疗或所有持续效果 |

### 本地回归

- `Play3.log` 的 36 项和 `Restart.log` 的 7 项通过。使用 FairyGUI 实际点击与隔离测试档构造首通状态，覆盖切页、退出、取消、免费、双击、余额不足、报价过期、确认期间余额变化、可选防御、两种雕像、四项说明与升级入口、双页总等级、总等级 1→2 时基准伤害 100→110、旧档状态、跳过、毕业及跨进程读档。两次退出码均为 0，退出未见异常。用内存价格表副本模拟两项均收费，不改原资源。中间轮逐字显示未完时断言过早，等显示完后复验通过。截图见 `tab.png`、`free.png`、`Barracks.png`、`TotalLevel.png`。未模拟完整打完八关或导入玩家档。
- `ReleaseAudit.py` 含同级 UI 源工程检查通过，覆盖 59 个 UI 包、356 个组件、123 个发布文件、65 个发布关卡、57 个兵种。10 张超大源图是资源统计，不能直接计入压缩首包。见 `Audit.log`。
- `RunDouyinChecks.ps1` 通过。侧边栏、激励广告、战斗录屏、图鉴打开、每日礼包合计 105 项（16 + 16 + 43 + 16 + 14），使用模拟回调。见 `LocalChecks.log` 和 `DailyGift.log`。

## 本次本地构建

使用 Unity 2022.3.58f1c1、WebGL、TTSDK 6.7.3 新包体。副本只用 Unity 自带的 `BuildScriptPackedMode` 生成 Addressables，禁止随 Player 再构建。隔离工具初次直接引用另一程序集的校验器未编译通过，改为由工程原有 `IPreprocessBuildWithReport` 回调校验。见 `Build2.log` 的 LOCAL_ONLY 和首包检查通过记录，以及 `Match.log` 的 521 个运行时 C# 文件逐字节对比。原工程默认的上传构建器、预览入口和原输出目录均未调用。

### 分清本地代码包和联网资源

- [Unity 新包体说明](https://developer.open-douyin.com/docs/resource/zh-CN/mini-game/develop/guide/game-engine/rd-to-SCgame/unity-game-access/packaging-release/webgl-data-cdn-tutorial)列出 30 MB 上限。[普通代码包说明](https://developer.open-douyin.com/docs/resource/zh-CN/mini-game/develop/guide/basic-function/subpackages/introduction)给出主包 4 MB、默认总包及单分包 20 MB、开通虚拟支付后可至 30 MB 的口径。两套说明适用范围不同。项目本地按总包 27 MiB、主包 4 MiB、单分包 20 MiB 做保守检查，另列实际字节。最终以该应用实际配额和平台预检为准。
- 资源目录 `D:\CF-Workshop-46210d1e-local\Project\ServerData\Douyin-dev\WebGL` 内有 130 个 Bundle，共 207,957,645 字节。加上 catalog_Workshop20261220133957.json 和配对 hash 共 208,442,843 字节（198.79 MiB）。逐项比对了本地文件、目录声明的大小、HTTPS 链接和 UnityFS 文件头，另存 `RemoteSHA256SUMS`。空组 LevelObjects 无 Schema，确认没有条目。见 `Remote.log`。
- 用 Unity Addressables 解析本次目录。启动标签 StartupPreload 有 232 个条目，关联 9 包共 20,372,750 字节。StartupMenuScene 关联 9 包共 21,884,325 字节。两者合并去重为 15 包共 32,169,852 字节（30.68 MiB），详见 `Catalog.log` 和 `StartupBundles.tsv`。最大三项是首屏资源、菜单场景和 UI 音频。该数字不含启动后的其它动态请求，也不代表扣除缓存后的实测流量。后续优先实测弱网与冷启动，再决定是否拆分 UI 音频和非首屏依赖。

### 导出物和包体处理

新客户端为 `D:\CF-Workshop-46210d1e-local\Delivery\tt-minigame`，原始导出留在 `D:\CF-Workshop-46210d1e-local\Export\tt-minigame`。原始目录与交付目录均为 **24,716,000 字节（23.57 MiB）**。不要导入整个 Export，里面另有 Unity 未压缩中间产物。此次没有导出 webgl.symbols.json，没有从新包删减资源或调试文件，未复用其它版本的符号。

| 范围 | 字节 | MiB |
| --- | ---: | ---: |
| 主包（扣除三个分包） | 555,693 | 0.53 |
| data-package | 15,868,138 | 15.13 |
| wasmcode | 7,774,526 | 7.41 |
| StreamingAssets | 517,643 | 0.49 |

- 总量高于普通 20 MB 档，低于 Unity 新格式文档的 30 MB 和本地预算。没有证据确认该应用实际生效的是普通 20 MB 档。若平台实际只给 20 MB，仍需进一步减包并复验。未启用 Data CDN，未更动云端策略。Unity 原始未压缩报告中较大项为 SourceHanSansSC-Bold SDF（8.3 MB）和战斗开场 RuleTitles、Ink（各 4 MB），不能将这些原始数值直接当作删减后可节省的包体。
- 在已有未提交的 [CheckDouyinSize.py](Tools/CheckDouyinSize.py) 上增加主包和分包独立预算、空目录和重叠检查、校验 Brotli 文件实际内容与 TTSDK 6.7.3 的文件标识、检查子目录脚本引用符号、核对副本和原件并生成包外 SHA256SUMS。原有独立交付目录与符号分离机制保留。正式原包未发现超限或夹带符号，主要改进是拦截错误打包，实测没有额外减重。8 项测试含字节损坏、超限和覆盖保护通过，见 `FinalSizeTests.log`。
- 导出为横屏 UnityPlugin 4.31.0。项目根配置和新导出的 project.config.json、game.js 中 AppID 与 Unity 设置一致。根配置仍指向不存在的旧 ZIP，Stark 设置仍留旧输出路径，本轮只在副本中重定向。项目默认构建器带上传功能，不能作为纯离线复测入口。
- 两个 Brotli 文件的压缩内容标识、解压后与原始数据及代码逐字节比对、UnityWebData 文件头、WebAssembly 模块验证、8 个 JS 语法、4 个 JSON 解析、图像与脚本引用、内外资源目录一致性、SHA-256 清单复核通过。见 `FinalSize.log`、`FinalVerification.log`、`Delivery\SHA256SUMS`。这是离线产物验证，未在抖音模拟器中启动本次版本。

从仓库根目录可只读复查本次交付目录。仅在需要新的副本时才加 `--stage-release` 并给出未使用的目标路径。

```powershell
$b = 'D:\CF-Workshop-46210d1e-local'
& (uv python find) -B Docs/Tools/CheckDouyinSize.py "$b/Delivery/tt-minigame" --bundles "$b/Project/ServerData/Douyin-dev/WebGL"
node "$b/Validate.cjs" "$b/Delivery/tt-minigame" "$b/Project"
```

## 上线前还要完成

1. **资源环境**。当前 Profile 为 `Douyin-TOS-dev`。项目启用远端目录，菜单和预加载资源依赖下载。对照[版本提审指引](https://developer.open-douyin.com/docs/resource/zh-CN/mini-game/guide/minigame/examineguide)，需确认正式安全域名、下载白名单、HTTPS、版本路径和回滚策略，准备与客户端匹配的正式目录、哈希和所有 Bundle。正式环境或地址改变后重新构建复验。未请求线上 URL，不能据本地存在推断已部署或可用。
2. **应用与资质**。核对目标应用、主体、[作品备案或已有版号](https://developer.open-douyin.com/docs/resource/zh-CN/mini-game/guide/minigame/game-filing-application-works)、适用的防沉迷实名要求、[隐私指引和授权](https://developer.open-douyin.com/docs/resource/zh-CN/mini-game/develop/guide/open-ability/user-info/user-privacy)、录屏分享及广告实际处理的数据，备齐提审资料和测试路径。当前仅确认本地工程信息，不对后台状态作推断。
3. **平台能力**。[必接清单](https://developer.open-douyin.com/docs/resource/zh-CN/mini-game/guide/minigame/essential-skills)要求侧边栏复访。项目有 `TT.NavigateToScene`、`TT.CreateRewardedVideoAd`、`TT.GetGameRecorder`、`TT.ShareAppMessage`。默认激励广告位非空，6 个入口覆盖字段为空，按 `RewardedAdSettings.Resolve` 使用传入值或默认值，需核对实际广告位归属及可用性。默认小游戏存档后端是 `DouyinLocalSaveStorage`，没有做云档迁移。运行时代码未发现现金内购调用，若变现范围包含内购，还需核对客服等条件项。
4. **真机和预检**。安装的开发者工具为 4.5.7.0。按[新包体说明](https://developer.open-douyin.com/docs/resource/zh-CN/mini-game/develop/guide/game-engine/rd-to-SCgame/unity-game-access/install-connect/unity-new)关注抖音 35.0.0 以下兼容性。待 Android、iOS 清缓存首启、弱网重试、首局与首通回工坊、断线和重启存档、侧边栏冷热启动及跨日防重、激励广告取消与完播、录屏拒绝权限和分享取消、帧率与内存峰值验证。按[开发者工具说明](https://developer.open-douyin.com/docs/resource/zh-CN/mini-game/develop/dev-tools/mini-app-developer-instrument)，上传环节有能力预检。此次未执行任何上传、体验版、线上预检、提审或发布。


## 旧包清单（仅清点）

新包通过本地核验后，按抖音导出标记、应用标识和相邻 QA 记录识别。以下只列独立客户端目录，未判断它们是否还在被某个开发者工具窗口使用。目录文件逻辑大小合计 **101,657,061 字节（96.95 MiB）**，实际释放为零。

| 完整路径 | 用途 | 字节 | MiB |
| --- | --- | ---: | ---: |
| `D:\ttMiniGame-reentry-current-20261127\tt-minigame` | 旧回访测试导出，按目录名识别 | 27,430,958 | 26.16 |
| `D:\CageFight-Douyin-20261220-1645\tt-minigame` | 战斗 HUD、建造拖放与多分辨率 | 24,719,549 | 23.57 |
| `D:\CageFight-Douyin-20261220-1741\tt-minigame` | 摇杆范围、拖动与释放 | 24,756,237 | 23.61 |
| `D:\CageFight-Douyin-20261220-1952\tt-minigame` | 摇杆长拖、反向和松手 | 24,750,317 | 23.60 |

范围覆盖 D 盘和用户目录下匹配 CageFight、ttMiniGame 等名称的输出、备份、临时目录，以及桌面和下载中的包标记。未遍历无关软件、资源库或解开备份。明细见 `D:\CF-Workshop-46210d1e-local\PackageInventory.csv`，保留项有嵌套，不可相加。

- **保留上级目录**，包括独立 Symbols、QA 证据、资源、原始和本轮构建、存档、基线、备份和工作目录。1437 和 1524 目录内已无对应 tt-minigame 子目录，保留现有 ServerData、验收资料等。
- `D:\ttMiniGame\tt-minigame` 是指向已不存在的 `D:\CageFight-Douyin-20261023\tt-minigame` 的目录联接，未跟随、未改动。美术基线、已校验归档、CageFight-Archive 中的包和符号均不作为独立清理候选。
