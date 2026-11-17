# Three companion presentation pass

Scope: existing engineer weapon visuals only. No damage, range, rate, target-selection or collision-radius tuning. No camera shake, global hit-stop, UI changes or package installation in the Unity project.

Existing direction retained: hand-drawn dark outlines, worn metal and muted woodland colors; amber for rivets, pale green air for the broom, blue for magnetic energy. The skill's 3D lighting/shading guidance was not applied to this 2D scene.

Changes:
- Rivet: separate barrel recoil, body reaction/settling, short tapered amber trail and directional sparks.
- Broom: anticipation tilt and release swing instead of uniform whole-sprite scaling; delayed hanging ornament swing; wind blade expands rapidly, with a short low-opacity wake.
- Magnet: charged wrench vibration, local pole arc, launch recoil, returning wrench aligns with the dock, catch compression and short docking transient.
- All: motion leans with follow velocity, brief event particles reuse one bounded system per engineer, trails clear on pooled reuse, scaled-time pause, authored transient sounds use the existing AudioManager channel pool and volume controls.

Editable controls: CompanionFeedback.motion, volume and sound clips; particle modules and projectile TrailRenderer on the authored prefabs. Materials are transparent Sprites/Default, while existing character/body sprites retain their unlit materials and mip settings.

Restore point: output/CompanionPolish/restore (runtime/editor sources, all three engineer prefabs and original weapon assets). Existing unrelated working-tree changes were preserved.
Regenerate presentation: CompanionPolishSetup.Build(). This adds presentation without resetting gameplay values. Original weapon setup rebuilds must be followed by this presentation setup.

Validation: live stage checks exercise each real weapon's firing and damage events, motion, sound requests accepted by AudioManager, pause, stable particle-system count, cleared pooled trails and owner cleanup. Check validation.txt for the completed run. Audio acceptance is verified programmatically; final subjective sound mixing should be judged in the user's normal game audio setup.

Scoped visual assessment (subjective): feedback visibility 2 -> 3, style coherence 3 -> 3, silhouette/readability 4 -> 4. After the first capture pass, added controlled continuous captures and hid the existing player in the temporary test session to remove overlapping companion visuals. Environment lighting and UI were outside this change.

Guidance read: craft-game-floors SKILL.md; references/game-feel.md, vfx.md, game-audio.md, visual-scorecard.md; unity-pipeline SKILL.md. This project has no Pipeline package; existing opt-in Editor validation hooks and a separate batch Editor were used.
API references: https://docs.unity3d.com/2022.3/Documentation/ScriptReference/ParticleSystem.Emit.html
https://docs.unity3d.com/2022.3/Documentation/ScriptReference/TrailRenderer.html
https://docs.unity3d.com/2022.3/Documentation/ScriptReference/AudioClip.Create.html

Other troops: ProjectileDirector is the common directed-movement entry and DamageSource owns damage. Those can accept a separate presentation component while retaining their movement/damage logic. SubProjectile and specialized explosive/smoke/buff projectiles need individual reset/lifetime checks. They were inspected, not modified, in this pass.

Final verification: 104 PASS, 0 FAIL (presentation 28; rivet regression 23; broom regression 26; returning wrench regression 27). All four validation runs completed; three regression batch processes exited with code 0. No compile errors or exception entries found in their fresh logs. Continuous preview captures: 60 frames per rig at 30 fps, encoded as rig0.gif / rig1.gif / rig2.gif under output/CompanionPolish. GIFs are silent previews; sound requests were separately validated through AudioManager.
