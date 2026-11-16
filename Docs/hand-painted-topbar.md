# Hand-painted home header

The approved flat illustrated header replaces the previous combined currency plate.
Its design size is 900 × 156 at (40, 8) in the 1920 × 824 menu. The menu bridge
keeps it inside the screen safe area. Currency values remain live text with
thousands separators; the two video targets retain the existing rewarded-ad callbacks.

The avatar loader is named `Avatar`; the silhouette is only a placeholder. No
profile action or account integration has been added.

## Artwork and authoring

- Runtime backing: `Assets/Resources/FairyGUI/TopBar/HandPaintedBase.png`.
- Backing source copy: sibling UI project, `assets/MainMenu/Art/HandPaintedBase.png`.
- Existing icons: Shop `ui://cgshop01tb9fvoo` and `ui://cgshop01tb9fvop`.
- Authoring sync: `node Design/Install-MenuTopBar.cjs` updates the sibling FairyGUI
  project's `TopBar.xml`, package registration and menu instance.
- `FairyGuiMenuTopBar.Install` also replaces older published headers at runtime,
  so this update does not depend on republishing existing remote menu atlases.
- The new backing was generated using the built-in image generation tool, then
  its transparent margin was trimmed for predictable layout. No generated coin
  or diamond substitutes are used.

## Final backing generation prompt

Production game asset extraction from reference. Output ONLY the flat hand-painted brown outer supporting HUD BASE from the enlarged upper portion of reference image, isolated on genuine transparent alpha. Entire image is one long wide horizontal backing, aspect approx 5.8:1. Preserve exact accepted matte flat gouache brown style, subtly rough hand-drawn black outline, dry brush texture and irregular chipped perimeter. Left segment is slightly taller, with a shallow step down at x16 percent to the resource-side band, matching reference silhouette. NO thickness, no bevels, no drop shadows, no side faces, no highlighted top edge. It looks like a flat painted brown paper label, NOT a physical wooden slab. Very sparse soft brush mottling, no detailed wood grain. REMOVE ALL foreground elements from the backing: NO portrait frame, NO silhouette, NO dark counter strips, NO icons, NO gold ingot, NO diamond, NO video buttons, NO text or numbers. Just one blank continuous flat brown backplate with its subtle painted brushwork, intact empty fill across its whole surface. No holes. This will be overlaid with real game UI controls separately. No background image, no scene, no presentation board, no bottom game preview. Asset must be tightly framed and large within canvas, with only small equal transparent safety margins around its perimeter. Broad but flat silhouette approx width 1500 height260, matching the top outer HUD shape in reference. Genuine transparent outside.

## Verification

- Runtime C# build completed with zero errors.
- Unity 2022.3 batch Play Mode loaded the published menu packages and rendered
  the new header with the actual configured TMP font and original Shop icons.
- Verified avatar loader, both separate reward targets and both currency textures.
- Screenshot: `output/TopBar-Unity-preview.png` (rendered with sample values).
- No live advertisement was requested during verification.
