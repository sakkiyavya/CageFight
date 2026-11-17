# Scavenger stone presentation
Scope: Scavenger.prefab and Bullet-Stone-Scavenger.prefab only, plus two presentation scripts and two short audio assets.
- Existing attack animation/event triggers a small release sweep and a soft throwing sound.
- Stone sprite is on a separate child, at original visual size, tumbling at 640 degrees/sec; projectile root movement and collider remain unchanged.
- Short low-opacity earth-colored trail and seven short-lived impact chips.
- Impact audio throttled per shooter; sound uses the existing AudioManager.
- OnDisable clears trails, particles and visual rotation for pooled reuse.
- Uses the existing DamageSource.HitConfirmed notification introduced for Mouse eyes.
Editable: ScavengerFeedback.volume, ScavengerStoneFeedback.spinSpeed, StoneVisual local scale and authored particle modules.
Backup before editing: output/ScavengerPolish/restore.
Authored directly in prefab YAML with new component/asset GUIDs; no Unity session was controlled.
Per user instruction, no compilation check, automated tests or Play Mode/visual verification were performed. User will verify in Unity.

