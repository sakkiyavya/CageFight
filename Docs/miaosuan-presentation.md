# Miaosuan presentation
Miaosuan and Bullet-Miaosuan only. Existing abacus bead sprite, root scale 0.61, speed 17, single hit, 36-degree spread configuration and attack animation retained.
ProjectileVisual remains local scale 1. Small +/-12-degree bead flutter instead of full spinning, with a very short narrow low-opacity bronze wake.
Release effect/audio throttled to one per 0.10 s per unit; impact chips to one group of three per 0.045 s; impact sound to one per 0.12 s. This prevents ten-shot attacks from stacking too many effects. Throttles affect presentation only.
Existing OnAtt and HitConfirmed hooks; AudioManager plays the short dry bead-click sounds. Object pooling clears visual rotation/trail/particles.
Backups: output/MiaosuanPolish/restore.
No compilation checks, automated tests, Unity session control or visual/gameplay verification performed, as requested by the user.
