# Card and dice presentation
Edited Board friend / Dice hand and their existing Bullet prefabs. Original root scale, collider, ProjectileDirector speed, damage and unit abilities retained.
TabletopAttackFeedback: style-specific release sweep, impact particles and short audio through AudioManager.
TabletopProjectileFeedback: Card uses small +/-18 degree visual flutter; Dice uses continuous 540 degree/s visual roll. Neither rotates the projectile root/collider. Separate ProjectileVisual child stays at unit local scale (no enlargement).
Short transparent wakes reset with object-pool release. Impact events reuse DamageSource.HitConfirmed. Release and impact audio are separate synthesized transients (paper swipe versus dry dice clack).
Backups: output/TabletopPolish/restore.
User explicitly requested self-verification: no compile checks, automated tests, Unity UI actions, or gameplay/visual verification were run.
