# 第二章战斗场景

场景：`Assets/Scenes/Chapter2Battle.unity`。从已保存的 `ToolTest 1.unity` 通过 Unity 场景 API 复制，保留原场景、战斗系统和 72×8 网格。

## 图层与坐标

- 后景：`BackGround-Chapter2` 使用 `Map-2-Backdrop.png`，保留 `BackGroud` 排序层及原场景的世界包围盒。`EngineerCameraFollow` 显式引用该渲染器，沿用原有镜头边界、纵向覆盖和后景缓动。
- 中景/道路：`Map-Lawn` 使用 `Map-2-Lawn.png`。原图宽高与第一章不同，因此分别调整横纵缩放，使世界中心保持 `(35.69, 6.95)`、尺寸约 `92.68×15.31`。网格坐标和建筑位置无需迁移。
- 前景：已按要求删除额外添加的左右草丛，保留道路原图自带的装饰。

## 验证

`Tools/CageFight/Validate Chapter Two Battle Scene` 在第二章场景的编辑模式下可重复运行。验证时调用现有相机的 ClampCamera 方法；相机与后景变换在 finally 中恢复。

- 16:9、19.5:9；目标横坐标 0、36、72；纵坐标 0、8，共 12 个组合。
- 道路水平及底部覆盖、后景水平及顶部覆盖、道路与后景的纵向衔接检查通过。
- 无缺失脚本，网格为 72×8，无额外前景。
- Unity Camera.Render 截图与报告位于 `output/Chapter2/`。
- 编辑器及运行时代码编译通过。以上为场景渲染与结构验证，不代表已跑完第二章战斗关卡。

正式入口仍使用 ToolTest 1 共享场景，现已配置两章素材引用；LoadingState 按 chapterId 切换地图，无需另加载第二章场景。第一章为全局 Stage1–Stage22，第二章首关为 Stage23（界面显示第二章第1关）。存档与解锁继续使用全局编号。

章节素材隔离：两个战斗场景中的 `ChapterBattleEnvironment` 在启动时恢复第一章矿洞底图，进入关卡时由 `LoadingState` 按 `StageConfig.chapterId` 切换。第一章使用 Map-1 道路和后景；第二章使用 Map-2 素材。即使从第二章场景直接运行菜单并选择第一章，也不会沿用第二章地图。切换保持道路世界边界及网格对齐。

章节逻辑复检：`Tools/CageFight/Repair and Audit Chapter Logic` 检查素材切换、世界边界、全局编号与 Addressables 注册。报告 `output/ChapterLogicAudit.txt`；实际选关回归报告 `output/ChapterValidation/results.txt`。修改场景、关卡和代码后，发布版需要重新构建并发布 Addressables 及客户端。
