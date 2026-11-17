# Hover magnetic wrench
Default mouse engineer: Assets/RemoteResource/Prefabricated body/Engineer/Mouse engineer-1.prefab.

The blue magnetic companion stays upper-left in world space, scans for enemies, charges for 0.22 seconds and throws a silver spinning wrench. One wrench may be in flight. Outbound travel extends 0.5 units beyond the target position (maximum range 7); the return follows the current dock, independent of the target remaining alive. Each enemy can take one damage event per leg, including compound hurtboxes. Damage uses the existing ICollide pipeline with engineer attribution.

Defaults: damage = 1.0 x attack per leg, outbound speed 9, return at least 12.15 or owner movement speed + 3, return cooldown 0.6 s. Projectile sweep radius 0.14, spin 900 degrees/s, maximum flight lifetime 8 s. These are initial balance values.

The docked wrench hides during flight and reappears on return. Pause uses scaled time; disabling the owner returns owned projectiles. Body width 1.05 and wrench width 0.85 before transparent margins. Unlit material, mipmaps and trilinear filtering match the other companions' anti-shimmer settings.

Art generated with imagegen from the approved blue magnetic drone concept, as separate transparent body and wrench sprites. Original outputs retained in the Codex generated_images folder. The existing two engineer weapons are unchanged.

Editor authoring: WrenchWeaponSetup.Build() creates the sprite imports, projectile prefab and default mouse companion. Write 'run' to Temp/WrenchWeapon.request in Edit Mode to rebuild and run live validation. Report and preview captures are in output/WrenchWeapon. Original engineer prefab backup: output/WrenchWeapon/restore/MouseEngineer.prefab.
