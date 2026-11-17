# CageFight 架构检查与优化

本轮完成项目自有 Runtime、Editor 代码的结构盘点，以及核心共享生命周期的检查与修复。覆盖 388 个 C# 文件、101618 行、4 个自有程序集，包含链接的 CageFight-Tools 目录；第三方 SDK 不作为改写对象。结构盘点不等于每个技能行为均已逐行证明正确。

## 已完成的修改

| 范围 | 修改与原因 |
| --- | --- |
| 对象池 | 防止重复回收与 OnDisable 重入；跳过已销毁空闲对象；清池保留借出对象；销毁时清理根节点和单例。 |
| Addressables 资源 | 区分注册表、关卡、持久音频和进行中句柄的所有权；失败及销毁释放；加载代次阻止旧关卡回写；请求以类型和键区分；合并六类加载分支。 |
| 资源注册表 | 六类注册表统一缓存失效契约；编辑器写入、OnEnable、OnValidate 均失效；保留重复键先到优先；空默认配装不再抛异常。 |
| 战局状态 | 指挥官换队先注销旧索引；目标跟踪清除上一局引用；动态找位复用临时集合，保留随机调用顺序。 |
| BUFF 与投射物 | 攻击回血改为目标独立状态；吸血按十秒逐层到期；精准状态撤销来源登记并复用；池化投射物清除旧目标；跳字服务缺失不打断生命逻辑。 |
| FairyGUI | 失败、重置和外部移除后的包句柄正确释放；引导关闭兼容原生显示对象已销毁的情况；缓存计时文本对象，按显示秒数更新。 |
| 章节工具 | 验证根据当前关卡目录判断章节可用性；去除历史 Stage23 硬编码；清理已删除 Stage23 的悬空 Addressables 登记。 |

检查后保留了存档路径校验、串行写入与临时文件提交，以及现有战局退出时停止指挥官再回收实体的顺序。保留已有场景和用户修改的 StageSelect 发布资源；未恢复已删除的第二章关卡。

## 验证结果

使用主工程 Unity 2022.3.58f1c1，打开保存的 ToolTest 1 场景，在批处理 Editor 中执行真实 Play Mode 集成检查：

| 报告 | 通过 | 失败 |
| --- | ---: | ---: |
| output/Architecture/pool-validation.txt | 59 | 0 |
| output/ChapterValidation/results.txt | 62 | 0 |
| output/BattleValidation/results.txt | 48 | 0 |
| 合计 | 169 | 0 |

覆盖对象池边界、资源加载中销毁与跨关卡失效、注册表缓存、BUFF 隔离及跨帧撤销、UI 包失败释放、章节打开返回和两次战斗 HUD 创建与销毁。核心测试曾复现精准 BUFF 登记残留及引导界面拆卸空引用，修复后通过。日志中故意注入的 package failure 属于失败句柄测试。

运行时、三个 Editor 工程和去除 UNITY_EDITOR 的 Player 条件分支编译均为零错误。现有 SDK/序列化字段与程序集版本警告仍存在。并行 dotnet 编译共享依赖曾发生输出文件竞争，改为顺序重跑后通过；Unity 主工程编译及运行已通过。

git diff --check 通过。证据与源码哈希在 output/Architecture/validation-evidence.json；完整主工程日志为 output/Architecture/main-integration-unity.log。

## 后续建议与验证边界

Gameplay 与 UISystem 存在双向依赖；后续新增功能适合先抽取事件或展示接口，再考虑拆程序集。结构扫描列出的 24 项提示（例如状态组件延迟销毁、空 Unity 回调）只是候选项，未将文本匹配当成已证实的缺陷批量改写。

本轮未做目标设备性能采样、完整 WebGL/IL2CPP 构建、远程资源发布或所有兵种数值验收，不宣称 FPS、内存或加载速度改善比例。进一步性能工作应依据 Profiler 数据选择热点。

重跑结构盘点：node Docs/Tools/ArchitectureInventory.mjs。完整集成入口：ArchitectureIntegrationValidation.RunBatch（仅用于没有其他 Editor 占用工程时的批处理运行）。
