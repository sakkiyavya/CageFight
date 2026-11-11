# FairyGUI 发布流程

## 记住这一条

**UI 在 FairyGUI 里改，改完「发布」，产物自动进游戏工程。**

---

## 三个仓库

| 仓库 | 干什么 |
|---|---|
| `Documents\GitHub\UI` | UI 设计稿（改这里） |
| `Documents\GitHub\CageFight` | 游戏工程（产物进这里） |
| `Documents\GitHub\CageFight-Tools` | 12 个编辑器工具（跟 UI 无关） |

---

## 日常：改 UI（4 步）

1. FairyGUI 打开 `UI\CageFightUI.fairy`，改完保存
2. 「文件 → 发布」→ 产物落到 `CageFight\Assets\FairyGUI\`
3. Unity 里跑一次：`Tools → CageFight → FairyGUI 加入 Addressables 远程组`
4. 提交：产物提交到 CageFight，设计稿提交到 UI

> ⚠️ 只在**发版或联调前**发布。每次发布会重写约 130 MB，别天天发。

---

## 换新电脑（2 步）

1. 改 `UI\settings\Publish.json` 里的 `"path"`，指向自己的
   `<游戏目录>\Assets\FairyGUI`
2. FairyGUI 发布一次，再跑上面第 3 步

不做的后果：主菜单和选关退回旧界面，商店点了没反应。

---

## 发版前必做

打开 `Assets/Editor/StarkBuilderSetting.asset`：

| 字段 | 改成 | 为什么 |
|---|---|---|
| `symbolMode` | **0** | 省 8.4 MB 符号表 |
| `profiling` | **0** | 关性能面板 |

改完首包从约 9 MB 降到约 0.6 MB。

---

## 出问题先看这里

| 现象 | 原因 | 怎么办 |
|---|---|---|
| 卡在「请求远程包 Xxx」 | Addressables 的 Play Mode 脚本不对 | Groups 窗口左上角切到 `Use Asset Database (fastest)` |
| 组件双击打不开 | 不同包里有同名组件 | 组件改名，全工程唯一 |
| 金边不消失 / 选中态不对 | 没重新发布，或按钮没绑同一个 Controller | 重新发布；检查控制器关联 |
| 备份文件跑到 `Documents\GitHub\` 根下 | 编辑器工具路径探测问题 | 已修复（CageFight-Tools 提交 `0e76401`） |

## 两个禁忌

- **不要同时开多个 FairyGUI 编辑器**改同一个工程
- **不要手改 `assets/*.xml`**：必须在编辑器里改，否则重发布会被覆盖

---

## 附录：场景合并（可选）

多人同时改场景/预制体时，可启用 Unity 自带的合并工具。取消 `.gitattributes` 里 `merge=unityyamlmerge` 的注释，再配置：

```powershell
$merge = "C:\Program Files\Unity\Hub\Editor\2022.3.58f1c1\Editor\Data\Tools\UnityYAMLMerge.exe"
git config merge.unityyamlmerge.driver "`"$merge`" merge -p %O %A %B %L %P"
```
