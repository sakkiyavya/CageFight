# CageFight 抖音小游戏修复与验收记录

**本地验证通过，尚未完成提审验证。** 使用 Unity 2022.3.58f1、WebGL、TTSDK 6.7.3 和 UnityPlugin 4.31.0。工程使用激励广告和本地存档。代码清单中的勾选表示已实现，真机验收及平台预检单独记录。

依据[必接能力清单](https://developer.open-douyin.com/docs/resource/zh-CN/mini-game/guide/minigame/essential-skills)，侧边栏是通用必接项。当前未发现现金内购或玩家自由输入，本轮不新增支付、客服、文字检测、账号或云存档。录屏分享在[审核 FAQ](https://developer.open-douyin.com/docs/resource/zh-CN/mini-game/guide/contactus/record-share)中有拒审案例，按降低审核风险安排，单独验收。

## 本地验证结果

| 检查项 | 实测结果 |
| --- | --- |
| 逻辑与回调 | [侧边栏](Tools/SidebarRevisitCheck.cs) 16 项、[激励广告](Tools/RewardedVideoCheck.cs) 16 项、[录屏](Tools/BattleRecorderCheck.cs) 30 项、[礼包](Tools/DailyGiftCheck.ps1) 14 项，共 76 项通过。使用模拟宿主回调和测试存档，未调用真实广告或发布器 |
| Unity 实际菜单 | 批处理加载 59 组已发布 FairyGUI 包，创建 `MainMenu/MenuMain`。验证入口显隐、可点击状态、目标页 `Sidebar` 和 195 × 64 的动态文字按钮。未验证手机渲染和触控 |
| 资源与配置 | 发布资源模式通过，覆盖 123 个 UI 文件、65 个发版关卡和两款每日礼包。默认完整审计未通过，缺少同级 UI 工程的 `../UI/settings/PackageGroup.json`，无法核对源文件引用 |
| 本地构建 | 在隔离副本使用本地 Addressables 构建器和 TTSDK 新包体流程导出成功。520 个运行时 C# 文件和礼包资源与工作区一致。空分组 `LevelObjects` 缺少 Schema，已确认没有资源条目 |
| 导出检查 | 导出配置与 game.js 的 AppID 均匹配 Unity 设置，默认广告位非空。4 个 JSON 可解析，5 个 JS 通过语法检查，分包路径、数据文件大小和启动文件引用一致。远程目录使用 HTTPS 开发环境，未核对正式后台归属和网络可用性 |

运行以下命令可在项目根目录复测逻辑及发布资源。第一条使用 PowerShell 7.2 及以上版本，Unity 路径按安装位置调整。补齐同级 UI 工程后再运行最后一条，完整检查仍会对缺失的源工程报错。

```powershell
./Docs/Tools/RunDouyinChecks.ps1 -UnityEditor D:/Unity/UnityEditor/2022.3.58f1/Editor/Unity.exe
python -B Docs/Tools/ReleaseAudit.py --published-ui-only
python -B Docs/Tools/ReleaseAudit.py
```

## 提审前优先处理包体

本机验证包位于 `Library/DYCheck/Project/LocalExport/tt-minigame`，日志位于 `Library/DYCheck/Unity-final.log`。两者在 Unity 的本机缓存下，清理 Library 后需要重新构建。本次未上传远程资源、测试版本或提审包。

- 已使用 Brotli 压缩。导出目录 17 个文件共 44,737,659 字节，约 42.67 MiB。数据分包 34.24 MiB，代码分包 7.44 MiB。仅数据分包就超过[官方 Data CDN 说明](https://developer.open-douyin.com/docs/resource/zh-CN/mini-game/develop/guide/game-engine/rd-to-SCgame/unity-game-access/packaging-release/webgl-data-cdn-tutorial)列出的 30 MB。目录总量和平台计量可能不同，按[新包体说明](https://developer.open-douyin.com/docs/resource/zh-CN/mini-game/develop/guide/game-engine/rd-to-SCgame/unity-game-access/install-connect/unity-new)使用开发者工具实测。
- 首轮 Unity 报告中纹理占未压缩资源的 93.5%。优先检查 `SourceHanSansSC-Bold SDF.asset` 的字形使用范围、`BattleOpening` 的 RuleTitles 和 Ink，以及 `BookTheatre`、`BookCards` 的图集。先核查重复引用和是否必须随首包加载，再评估按需加载。每轮重打包后比较压缩产物，复测断网启动、首次开战和图鉴。未压缩资源大小不能直接换算为减包收益。
- 当前未改画质、字体或 CDN。若压缩和资源拆分仍不能满足限制，再评估 Data CDN。官方提示该模式有启动开销，并建议升级至 TTSDK 6.9.1 或以上再使用。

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

- [x] 新增 [DouyinBattleRecorder.cs](../Assets/Runtime/TTSDK/DouyinBattleRecorder.cs)。每局分配独立编号，跟踪启动中、录制中、停止中、可分享、分享中和不可用状态。只保留当前局的临时路径，不写入玩家存档。所有回调校验编号，结束、超时和异常只能收尾一次。
- [x] 在 [GameplayState](../Assets/Runtime/GameManager/ProcedureFSM/GameplayState.cs) 确认关卡初始化成功，待 [SceneFSM](../Assets/Runtime/GameManager/ProcedureFSM/SceneFSM.cs) 的加载遮罩消失后启动。检查宿主、SDK 就绪和能力支持，调用 `TT.GetGameRecorder().Start`，显式设置最长 300 秒。录制时清楚提示状态并允许关闭，不录制声音。编辑器、测试关卡、未授权或不支持时允许正常游戏。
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
