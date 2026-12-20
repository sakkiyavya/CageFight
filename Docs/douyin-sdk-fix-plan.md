# CageFight 抖音小游戏修复与验收记录

**本地验证通过，尚未完成提审验证。** 使用 Unity 2022.3.58f1、WebGL、TTSDK 6.7.3 和 UnityPlugin 4.31.0。工程使用激励广告和本地存档。代码清单中的勾选表示已实现，真机验收及平台预检单独记录。

依据[必接能力清单](https://developer.open-douyin.com/docs/resource/zh-CN/mini-game/guide/minigame/essential-skills)，侧边栏是通用必接项。当前未发现现金内购或玩家自由输入，本轮不新增支付、客服、文字检测、账号或云存档。录屏分享在[审核 FAQ](https://developer.open-douyin.com/docs/resource/zh-CN/mini-game/guide/contactus/record-share)中有拒审案例，按降低审核风险安排，单独验收。

## 本地验证结果

| 检查项 | 实测结果 |
| --- | --- |
| 逻辑与回调 | [侧边栏](Tools/SidebarRevisitCheck.cs) 16 项、[激励广告](Tools/RewardedVideoCheck.cs) 16 项、[录屏](Tools/BattleRecorderCheck.cs) 43 项、[礼包](Tools/DailyGiftCheck.ps1) 14 项、[图鉴按需加载](Tools/BookOpeningCheck.cs) 16 项，共 105 项通过。使用模拟宿主回调和测试存档，未调用真实广告或发布器 |
| Unity 实际菜单 | 批处理加载 59 组已发布 FairyGUI 包，创建 `MainMenu/MenuMain`。验证入口显隐、可点击状态、目标页 `Sidebar` 和 195 × 64 的动态文字按钮。未验证手机渲染和触控 |
| 资源与配置 | 发布资源模式通过，覆盖 123 个 UI 文件、65 个发版关卡、两款每日礼包和远程分组。默认完整审计未通过，缺少同级 UI 工程的 `../UI/settings/PackageGroup.json`，无法核对源文件引用 |
| 本地构建 | 在隔离副本使用本地 Addressables 构建器和 TTSDK 新包体流程导出成功。521 个运行时 C# 文件和礼包资源与工作区一致。空分组 `LevelObjects` 缺少 Schema，已确认没有资源条目 |
| 导出检查 | 导出配置与 game.js 的 AppID 均匹配 Unity 设置，默认广告位非空。4 个 JSON 可解析，5 个 JS 通过语法检查，分包路径、数据文件大小和启动文件引用一致。远程目录使用 HTTPS 开发环境，未核对正式后台归属和网络可用性 |

运行以下命令可在项目根目录复测逻辑及发布资源。第一条使用 PowerShell 7.2 及以上版本，Unity 路径按安装位置调整。补齐同级 UI 工程后再运行最后一条，完整检查仍会对缺失的源工程报错。

```powershell
./Docs/Tools/RunDouyinChecks.ps1 -UnityEditor D:/Unity/UnityEditor/2022.3.58f1/Editor/Unity.exe
python -B Docs/Tools/ReleaseAudit.py --published-ui-only
python -B Docs/Tools/ReleaseAudit.py
```

## 包体优化与本地交付

本机验证包位于 `Builds/DouyinLean/tt-minigame`。配套开发环境资源位于 `Builds/DouyinLean/ServerData/Douyin-dev/WebGL`。产物在 Git 忽略目录中，完整构建日志位于 `Library/DYCheck/Unity-Final.log`。资源目录初查把同一文件的 Texture2D 和 Sprite 当作两张图，改用纹理地址和唯一文件路径复核通过，结果见 `Library/DYCheck/Unity-CatalogLocal.log`。使用本地打包器跳过了项目默认的自动上传，未在平台部署或提审。

| 阶段 | 压缩数据文件 | 完整导出目录 |
| --- | ---: | ---: |
| 原始版本 | 34.24 MiB | 42.67 MiB |
| 归档三张未发现引用的旧图 | 30.31 MiB | 38.73 MiB |
| 同时优化启动图和 2D 渲染器 | 27.17 MiB | 仅单独测量 Data，未计算整包 |
| 再将图鉴、武器和音效转为按需加载 | 15.12 MiB | 23.55 MiB |

最终目录共 24,695,690 字节，较原始版本减少 19.11 MiB，降幅 44.8%。保留本地 Brotli 数据分包，未启用整包 Data CDN。以 27 MiB 作为本项目的本地检查目标。[官方新格式说明](https://developer.open-douyin.com/docs/resource/zh-CN/mini-game/develop/guide/game-engine/rd-to-SCgame/unity-game-access/install-connect/unity-new)要求按开发者工具的实际结果确认平台限制。

- 旧图连同原 GUID 保存在 `Assets/Editor/ArchivedBookCards`，方便恢复。启动背景和 Logo 仅 WebGL 端的最大导入尺寸分别改为 1024 和 512。2D 渲染器移除了未用的内置后处理数据引用。中文字体、开场动画切片和音频编码保持不变。
- [图鉴](../Assets/Runtime/UISystem/FairyGuiBookArt.cs)在菜单或战斗中首次打开时读取 `book_theatre`，6 张纹理分为 3 包，约 5.76 MiB。成功后复用，允许超时、取消和重新打开。共享矿石图集和翻页音效仍在本地。
- [菜单预览](../Assets/Runtime/GameManager/RemoteStartup.cs)通过 `StartupPreload` 获取 25 张共用纹理和预览配置，增加约 2.17 MiB 启动下载。[首场战斗](../Assets/Runtime/ResourcesSystem/ResourceManager.cs)再加载约 6.13 MiB 的完整武器配置、特效和声音，和关卡请求并行。玩家和敌方共用整套战斗配置，校验失败时走关卡加载失败流程。后续关卡复用已加载的资源。
- 远程目录比原始构建多 5 个资源包。完整目录包含 127 个 Bundle，以及配对的资源目录和哈希文件。发布前检查正式环境、版本隔离和域名，避免覆盖已上线版本的同名目录文件。先确保对应资源已部署可下载，再验证该环境的客户端。仅导入本地游戏包不能完成远程加载验证。

在项目根目录执行下面的命令，可复查实际输出体积和远程资源是否齐全。

```powershell
python -B Docs/Tools/CheckDouyinSize.py Builds/DouyinLean/tt-minigame --bundles Builds/DouyinLean/ServerData/Douyin-dev/WebGL
```

检查命令默认按目录中的全部文件计量，包括 Unity 生成的 `webgl.symbols.json`。如果新格式导出包含这份调试符号，可用下列命令生成独立交付副本。目标目录须尚未创建，且位于导出目录之外。

```powershell
python -B Docs/Tools/CheckDouyinSize.py Builds/DouyinLean/tt-minigame --bundles Builds/DouyinLean/ServerData/Douyin-dev/WebGL --stage-release Builds/DouyinRelease
```

工具保留原始导出，跳过开发者工具的根目录缓存 `.dy-game-cache`，将符号另存到 `Symbols`。如果根目录脚本显式引用了符号文件，工具会停止并提示人工检查。副本通过相同的大小和资源检查后，再从新目录导入 `tt-minigame`。保留同版本的符号供排查崩溃使用。

**待真机回归**　清缓存冷启动，核对背景与 Logo 清晰度、首页武器预览和商店。首次进关测试下载失败返回、重试、敌我武器和击中特效。分别从主菜单和战斗打开图鉴，测试首次加载、取消、弱网重试、翻页及招募引导。检查暗法师和流星效果，并比较第二次进入的等待时间。

## 1. 钥匙礼包改为单次激励

**当前规则**　黄铜和水晶钥匙各自每天最多领 3 次，每次完整观看 1 条得对应钥匙 1 把。两类都领满时，所需广告由 18 条降至 6 条，每日最多仍产出 6 把钥匙。评估广告收益时单独观察此变化。

- [x] 在 [ShopGiftPackCatalog.cs](../Assets/Runtime/UISystem/Shop/ShopGiftPackCatalog.cs) 中保留支付枚举的序列化值 4，改为 `DailyVideo = 4`。用 `IsDailyVideo` 判断限领，`Video` 和 `DailyVideo` 的 `VideosNeeded` 都固定为 1。移除连看次数的运行时依赖，兼容期保留旧字段并隐藏配置入口，更新价格、校验及提示。直接改成普通 `Video` 会绕过每日限领。
- [x] 在 [ShopGiftPackCatalog.asset](../Assets/Resources/Shop/ShopGiftPackCatalog.asset) 中将两款钥匙礼包的旧观看次数设为 1，保留各自的 `dailyClaimId`、`dailyClaimLimit`、钥匙数量与广告位。旧配置里残留的 `videosPerClaim` 不得改变新逻辑。
- [x] 在 [FairyGuiShopBridge.GiftPacks.cs](../Assets/Runtime/UISystem/Shop/FairyGuiShopBridge.GiftPacks.cs) 去掉递归提示、累计轮次和中断重看。确认框写明「看完 1 条广告，获得 1 把黄铜钥匙」及「今日已领 1/3」。看完即结算，取消、失败和超时不扣次数。防连点，广告返回后即使关闭了面板也应结算给原玩家。
- [x] 在 [UserGlobalInfo.cs](../Assets/Runtime/UserGlobalInfo/UserGlobalInfo.cs) 同步调整购买校验、每日计数和保存条件，复用 `TryPurchaseGiftPack` 与原存档字段。以成功回调日结算跨午夜观看，按当天额度再校验，避免旧日期判断吞奖。保留 [DouyinRewardedVideoAd.cs](../Assets/Runtime/TTSDK/DouyinRewardedVideoAd.cs) 对请求、完播和玩家身份的检查，累计广告数仍只由这里增加。
- [x] 复核累计 5、15、30、40、80 条解锁的额外礼包。每次观看都需独立兑现原广告奖励。第 40 条解锁的「超级礼包」另需看广告，界面已区分解锁条件和领取条件。保留原里程碑与一次性领取记录，禁止误改成连看。
- [x] [FairyGuiMenuBridge.ShowCatRaceUnlock](../Assets/Runtime/UISystem/GameStart/FairyGuiMenuBridge.cs) 复用首页金条广告的奖励数量和发奖逻辑，播放前展示单次所得。每次完播发放金条，保留原有的猫族解锁门槛与旧档进度。
- [x] 同步 [ReleaseAudit.py](Tools/ReleaseAudit.py) 的 `check_gifts`，校验每日礼包 ID 唯一、限额正确、不再依赖多次观看。复跑 [RewardedVideoCheck.cs](Tools/RewardedVideoCheck.cs) 的独立广告回调测试，另补购买与存档测试。

**回归场景**　每种钥匙从 0/3 到 3/3，第四次不弹广告。加载旧档 2/3 后只能再领一次，重启不重置，跨日恢复。测试中途取消、无填充、重复回调、切换玩家、跨午夜，核对钥匙、日次数、累计完播数和存档。回归招募刷新、金币钻石补给及胜利翻倍。

依据[小游戏行为规范 2.2.2](https://developer.open-douyin.com/docs/resource/zh-CN/mini-game/operation1/norms/game-rule)及[自审标准](https://developer.open-douyin.com/docs/resource/zh-CN/mini-game/operation1/norms/standards)。

## 2. 补齐 FairyGUI 侧边栏

- [x] 保留 [DouyinSidebarRevisit.cs](../Assets/Runtime/TTSDK/DouyinSidebarRevisit.cs) 的单次初始化、冷启动参数、`OnShow` 和 `TT.CheckScene`。将能力检测和跳转失败区分开，首次检测完成前隐藏入口。跳转失败后释放防重入状态，允许重试。
- [x] 在 [FairyGuiMenuBridge.cs](../Assets/Runtime/UISystem/GameStart/FairyGuiMenuBridge.cs) 创建菜单时同步 `chebianlanButton` 的可见和可点击状态，监听 `SidebarSupportChanged`、`SidebarReturnStateChanged` 和 `SidebarRequestFailed`。订阅后立即读取当前状态，处理检测先于 UI 完成的情况。菜单复用时避免重复绑定，销毁或重建时退订。旧版 [SidebarRevisitRewardButton.cs](../Assets/Runtime/UISystem/SDKButton/SidebarRevisitRewardButton.cs) 不控制这个 FairyGUI 按钮。
- [x] 支持且未回流显示「去首页侧边栏」，仅点击才调用 `TT.NavigateToScene`。跳转前收起面板，失败时给出「暂时无法打开侧边栏，请重试」。仅最近一次启动参数同时匹配 `homepage` 与 `sidebar_card` 才显示「领取奖励」。跳转成功、普通回前台、单独场景号均不发奖。
- [x] 继续用 `UserGlobalInfo.TryClaimDailyReward` 校验当天回流并保存。已领取显示「今日已领」，使用通用的首页侧边栏指引。按钮动态文字替换固定贴图，避免叠字。

**回归场景**　覆盖 SDK 延迟、宿主不支持、跳转失败后重试、普通启动、侧边栏冷启动及热返回、同日二次进入、跨日、连点和重启。当天只发一次，普通入口不误发。按[官方技术指南方案 3](https://developer.open-douyin.com/docs/resource/zh-CN/mini-game/develop/guide/open-ability/Introduction-for-tech)在手机测试指定版本，新游如需测试白名单提前安排。

## 3. 用现有 TTSDK 录制并分享本局战斗

本版只做玩家主动分享，不设奖励，不自动拉起发布器。复用已有 SDK 初始化，不另装插件。按[Unity 录屏接口](https://developer.open-douyin.com/docs/resource/zh-CN/mini-game/develop/api/c-api/media/record)、[游戏分享能力](https://developer.open-douyin.com/docs/resource/zh-CN/mini-game/develop/api/c-api/open-ability/game-share/share-module)和[运营指引](https://developer.open-douyin.com/docs/resource/zh-CN/mini-game/operation1/user-ops/gain-user/record-share)实现。

### 对局生命周期

- [x] 开局、重试、下一关均默认关闭录屏。[SceneFSM](../Assets/Runtime/GameManager/ProcedureFSM/SceneFSM.cs) 在战场可见后启用[战斗设置](../Assets/Runtime/UISystem/FairyGuiSettingsPanel.cs)中的「开始录屏」。只有玩家点击后，[DouyinBattleRecorder](../Assets/Runtime/TTSDK/DouyinBattleRecorder.cs) 才会分配录屏编号并尝试启动。未开启时不显示录制提示或结算分享按钮。SDK 延迟就绪、广告结束、返回前台及旧回调均不会自动启动录屏。
- [x] 每局最多录制一次，最长 300 秒，不录制声音。录制成功后显示「录制中 · 关闭」，点击即停止并放弃本局视频。只保留当前局的临时路径，不写入玩家存档。编辑器、测试关卡、未授权或不支持时允许正常游戏。
- [x] 在 `GameplayState.Exit` 开始处统一停录。正常胜负在结算演出前调用 `Stop`，中途退出、加载失败和重开丢弃本局。启动尚未完成就退出时，防止迟到回调留下后台录制。到时自动完成与手动停止共用一次处理，已完成的片段不再调用 `Stop`。
- [x] 战斗切后台时收尾一次，回前台不拼接不同片段。分享器引发的前后台切换不能清空正在分享的本局视频。录屏和分享均不得阻塞战斗、正常结算或存档。

### 界面与分享

| 路径 | 修改位置 | 行为 |
| --- | --- | --- |
| 普通胜利、失败、末关 | [BattleResultPresentation.OpenSettlement](../Assets/Runtime/UISystem/GameInfo/BattleResultPresentation.cs) 与 [BattleResultMotion](../Assets/Runtime/UISystem/GameInfo/BattleResultMotion.cs) | 复用现有按钮样式，独立增加「分享本局视频」。不遮挡胜利翻倍、重试、下一关或返回按钮 |
| 普通第一关首次通关 | [GameOverState](../Assets/Runtime/GameManager/ProcedureFSM/GameOverState.cs)、[FairyGuiMenuBridge](../Assets/Runtime/UISystem/GameStart/FairyGuiMenuBridge.cs)、[FairyGuiFirstClearRewards](../Assets/Runtime/UISystem/GameStart/FairyGuiFirstClearRewards.cs) | 当前会直接回主菜单。将对局编号随首通奖励传递，在首通弹窗另设分享按钮，保留「继续」和「查看法术」 |
| 备用结算界面 | [GameOverState](../Assets/Runtime/GameManager/ProcedureFSM/GameOverState.cs) 的 GameOverCanvas 分支 | 复用同一份本局状态，提供同等分享入口。能力不可用时保持原导航 |

- [x] 等待视频生成时显示「视频生成中」，超时或失败恢复可操作状态。片段不足 3 秒给出短局提示。无有效路径时不调起分享，避免误开摄像头。时长明显超过 15 秒的对局不主动裁成不足 15 秒的片段。
- [x] 点击后调用 `TT.ShareAppMessage`，参数为 `channel = "video"` 与 `extra.videoPath = 本局录屏路径`。分享与翻倍广告互斥。成功、失败和取消都释放按钮锁，取消后能重试。离开结果页或关闭首通弹窗时解除监听并释放本局引用。
- [x] 由 [BattleRecordingShare.cs](../Assets/Runtime/UISystem/GameInfo/BattleRecordingShare.cs) 统一处理结算分享。可在目标平台添加脚本定义符 `DOUYIN_DISABLE_BATTLE_RECORDING` 并重新构建来关闭该功能，异常时保留原结算流程。若关闭需重新检查当前版本的录屏审核要求。

**回归场景**　普通胜败、攻方超时、末关、首关首胜、快速重开、切后台、拒绝授权、短于 3 秒、超过 300 秒均需覆盖。模拟旧回调晚到、重复点击和广告同时触发。真机进入发布预览确认只含本局画面，取消返回后奖励不变，下一关仍可进入。成功回调用模拟测试覆盖，无需公开发布视频。

## 4. 尚待完成的正式包核验与交付

- [ ] 在正式后台确认 [Unity 构建配置](../Assets/Editor/StarkBuilderSetting.asset) 对应的目标应用和广告位归属。旧根配置与 Unity 的 AppID 不同，[本地预览脚本](../Assets/Editor/DouyinStorage/DouyinLocalPreviewBuild.cs) 会恢复旧配置。核对本次实际输出目录和生成的 `project.config.json`，避免误用旧包或直接覆盖根文件。
- [ ] 补齐同级 UI 源工程，复跑 `python -B Docs/Tools/ReleaseAudit.py`。以旧存档及新存档分别复测，记录已有问题和新增问题。重新构建目标 WebGL 包，检查广告位、远程资源环境和[安全域名](https://developer.open-douyin.com/docs/resource/zh-CN/mini-game/guide/minigame/examineguide)。
- [ ] 在目标 Android、iOS 真机分别测试一次完整流程，另覆盖不支持相应能力的宿主。重点确认 TTSDK 可以读取本局临时视频路径，能进入视频预览并取消，无需公开发布。记录设备、抖音版本、包版本、入口、预期及实际结果，保留侧边栏往返、广告前后余额和分享预览证据。
- [ ] 在授权的测试版本上传流程中执行[开发者工具预检](https://developer.open-douyin.com/docs/resource/zh-CN/mini-game/develop/dev-tools/mini-app-developer-instrument)。如果提示缺少侧边栏，检查实际导出包和 Unity 插件调用链。确认提审应用与资源环境无误。如属于已获版号的在运营游戏，另查[防沉迷渠道授权](https://developer.open-douyin.com/docs/resource/zh-CN/mini-game/guide/minigame/realnameauthentication)。

**交付条件**　逐项记录通过、失败或未测。无重复发奖、完播漏奖、无响应入口或跨局分享，保留正常战斗与存档流程。真机或后台未测的项目单列待确认。正式提审和发布不在本计划的执行范围内。
