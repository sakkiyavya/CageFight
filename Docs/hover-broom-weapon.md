# 扫帚猫：悬浮风铃扫帚

仅接入 `Broom cat.prefab`，不改变 Bababoyi 的铆钉炮和玩家配装存档。

- 左上跟随偏移 (-1.05, 2.55)，不随角色负缩放翻到右侧。
- 自动索敌，约 0.22 秒蓄风后发射一枚风刃，发射后冷却 1.2 秒。
- 基础伤害为角色 atk 的 1.2 倍，通过现有魔法伤害与命中流程结算；参数为初版可调值。
- 风刃速度 10、射程 7；连续路径检测，每发最多穿透三个不同敌人，多个碰撞体及后续帧不重复伤害。
- 风铃轻摆、扫帚蓄力轻微放大，提灯常亮。三张贴图启用 mipmap、三线性过滤及 Unlit 材质。
- 弹丸复用 GameObjectPool，工程师停用时归还在飞风刃，复用时清空命中集合。

素材在 `Assets/RemoteResource/EngineerWeapons/`：BroomBody.png、BroomChimes.png、WindBlade.png。
由内置 imagegen 根据批准稿分别生成；提示为提取独立透明部件，保持木质铜制扫帚、风铃提灯、向右飞行的青色月牙风刃，不含文字或背景。

`BroomWeaponSetup.Build()` 重建初始装置和弹丸；会重建 HoverBroomVisual 子层级。运行时调参位于 HoverBroomWeapon 与 WindBladeProjectile。

编辑模式写 `run` 到 `Temp/BroomWeapon.request` 触发运行检查，写 `build` 仅生成资源。
报告和截图保存在 `output/BroomWeapon/`，原预制体备份在其 restore 子目录。测试不保存场景或修改配装。
