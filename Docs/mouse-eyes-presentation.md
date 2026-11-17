# Mouse eyes arrow presentation

Scope: Mouse eyes only; shared Bullet-Arrow still serves the sentry tower. MouseEyesArrowFeedback checks the current DamageSource source after pool initialization and enables its effects only for a source with MouseEyesFeedback. Shared material/sorting and trail state restore on release.

Presentation: short bow-release arc at the existing ShootPoint, tapered muted straw-colored arrow wake, small directional wood/metal-colored impact chips, short string-release and impact transients via AudioManager. Original sprite and arrow/collider size are retained. Existing attack animation and MouseEyesAbility precision stacks remain intact.

Combat: speed 20, lifetime 5 s, collideTimes 2 and existing damage/target/alliance rules are retained. DamageSource adds a HitConfirmed notification after its existing accepted collision damage call; presentation subscribes/unsubscribes during pool lifecycle. No physics or damage is added by the feedback components.

Authored effects reuse prior feedback materials. The two WAV transients are synthesized in the explicit editor setup. No new packages. Restore files are in output/MouseEyesPolish/restore. Build: MouseEyesPolishSetup.Build(). Validation: write run to Temp/MouseEyesPolish.request in Edit Mode, or use MouseEyesPolishValidation.RunBatch with no other Editor open.

Verification includes real CharacterAI.ShootProjectile entry, original passive presence, combat parameter preservation, compound-hurtbox deduplication, friendly filtering, sound requests, effect expiry, pause, trail pool reset, non-mouse-eyes shared-arrow isolation and sentry prefab configuration.

Final check: 17 PASS / 0 FAIL in the live Editor. Includes the actual precision attack-rate change after CharacterAI.ShootProjectile. First visual pass showed low contrast on earth; the final pass slightly increased chip brightness/size and short trail opacity. Preview uses a controlled target fixture in the actual battle scene, with 30 frames at 30 fps; GIF has no audio. Unity returned to Edit Mode after validation.
