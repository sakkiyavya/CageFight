# 鼠族工兵 Bababoyi：悬浮铆钉炮

仅 `Bababoyi.prefab` 装备。保留原有专属法术、治疗和其他工程师行为。

## 接入

- `HoverRivetWeapon` 挂在工程师根节点；`HoverRivetVisual` 是可编辑子层级。
- 世界坐标偏移控制左上跟随，抵消角色负缩放和受击形变；机身不随炮管翻转。
- 炮管独立瞄准、后坐，火光短暂出现。暂停使用游戏时间，不继续射击。
- 使用可复用 Collider 查询列表，每 0.2 秒搜索一次；已有合法目标保持锁定。
- `RivetProjectile.prefab` 由 `GameObjectPool` 借出/归还，沿每帧路径 CircleCast，忽略友军、死亡及不可选中单位，每发最多结算一次。
- 伤害通过 `ICollide.OnCollide(Damage)`，source 为工程师；复用原有暴击、增伤、护甲、命中事件及死亡流程。单发基础伤害为 `GameObjectProperty.atk × damageMultiplier`。
- 子弹 Prefab 和图片通过工程师 Prefab 的序列化依赖加载，无需新增资源键、修改注册表或每发查找资源。
- 工程师回池时清理其所有在飞子弹；下一次启用重置计时和目标。

## 默认参数（初始手感，未做完整平衡）

| 参数 | 默认 |
|---|---|
| followOffset | (-0.95, 2.5) 世界单位 |
| range | 7 世界单位 |
| burstCount | 3 |
| shotInterval | 0.1 秒 |
| burstCooldown | 最后一发后等待 1 秒 |
| damageMultiplier | 0.8 |
| projectileSpeed | 16 世界单位/秒 |
| knockback | 0.15 |

参数可在鼠工程师预制体的 HoverRivetWeapon 组件调整。素材为四张 Single Sprite，不依赖新版 Sprite Editor 切片接口。更换素材后保持朝右方向，检查炮口节点位置。

## 素材

位置：`Assets/RemoteResource/EngineerWeapons/`，RivetBody、RivetBarrel、RivetRivet、RivetFlash 四张透明 PNG；Unity 导入最大 512，保留原图作为可替换源。

可读性修订：铆钉宽度从 0.24 增至 0.52 世界单位，碰撞半径及伤害保持原值。四张贴图启用 mipmap 和三线性过滤，降低小尺寸移动时细碎金属高光的闪烁；装置和弹丸使用 URP Sprite-Unlit 材质保持稳定亮度。跟随在较晚的 LateUpdate 阶段执行，显示开关只在状态发生变化时更新。

第二轮尺寸修订：机身与炮管整体再放大 15%（机身宽 0.828），炮口节点同比调整；铆钉再放大 10%（宽 0.572）。`RivetWeaponSetup.ResizeVisuals()` 可仅应用尺寸，不重建层级或覆盖战斗参数。编辑模式向请求文件写入 `resize` 可执行。

使用内置 imagegen，从已确认的悬浮铆钉炮设计提取，分别生成独立部件。最终提示模板：

> Extract and redraw as a single production sprite: [main drone body WITHOUT barrel / separate barrel assembly points RIGHT / single rivet projectile points RIGHT / muzzle flash points RIGHT]. Preserve the exact appearance and orientation from the reference, hand-painted rugged ink outlines. Remove every other part. One isolated object, centered, fills about 85% of canvas, transparent background with real alpha, no text, no shadow, no other objects, no grid. This is a game sprite asset.

## 重建和验证

`RivetWeaponSetup.Build()` 显式导入四张图片、生成弹丸 Prefab 并接入鼠工程师。仅在需要重新生成初始结构时调用，会重建 HoverRivetVisual 子层级。

编辑模式向 `Temp/RivetWeapon.request` 写入 `run`：重建后启动 Play Mode，执行跟随、阵营、命中、暂停、目标失效、对象池、正常关卡加载检查。写入 `build` 仅重建。

报告与截图：`output/RivetWeapon/`。测试结束退出 Play Mode，不保存关卡或修改玩家配装存档。

接入前 Bababoyi Prefab 备份：`output/RivetWeapon/restore/Bababoyi.prefab`。该预制体在本轮开始时没有未提交修改；其他原有修改未纳入本功能。
