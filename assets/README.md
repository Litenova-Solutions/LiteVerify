# LiteVerify Brand Assets

This folder holds the logo files and social images for LiteVerify, a [LiteNova Solutions](https://www.litenova.solutions) product: a zero-reflection, NativeAOT verification framework, deterministic simulation runner, and SMT theorem prover for .NET 11.

## The Mark

The LiteVerify mark is drawn on the same `240 x 240` grid as the other LiteNova Solutions product marks, at stroke weight `16`:

- The frame is `16` thick on all four sides, with outer corner radius `14` (`rx=14`) and inner corner radius `4` (`rx=4`) (`viewBox="0 0 240 240"`).
- The L path spans `x 38..82` and `y 56..184`.
- The saffron Architectural Straight Shield signifier sits to the right of the L, spanning `x 98..202` and `y 56..184`: a solid flat-top straight-sided shield (`rx=4` top corners matching the inner frame radius, tapering cleanly from `y 138` to a V-point at `(150, 184)`) punched cleanly with a negative-space checkmark (`16.5` stroke weight).
- Up to 48 pixels the small-cut files (`mark-small-*`, `icon-small.svg`, `icon-rounded-small.svg`) use stroke weight `20` with inner corner radius `3` and an optically widened shield (`x 94..204`, `y 60..180`) with a heavier `19`-stroke punched checkmark so the silhouette stays crisp at 16, 32, and 48 pixels.

## Colours

| Name | Hex | Use |
|---|---|---|
| Kohl navy | `#0F1B33` | Icon background; frame, L, and name on light backgrounds |
| Paper | `#F6F7FA` | Frame, L, and `Lite` on dark backgrounds |
| Saffron | `#EFA73A` | The Architectural Straight Shield signifier, and `Verify` on dark backgrounds |

The mono files use one colour for the whole mark: navy for light backgrounds, white for photos and dark backgrounds where saffron would not hold.

## Using the Logo

- Keep clear space of at least a quarter of the mark width on every side.
- Use the mark at 24 pixels or larger and the horizontal lockup with the mark at 24 pixels or taller. Below that, use the icon files.
- Use the `on-light` files on white or paper and the `on-dark` files on navy or other dark backgrounds.
- Do not recolour, stretch, rotate, outline, or add effects to the mark, and do not set the name in another typeface. The lockups set the name as live Manrope Bold text at weight `700`: the horizontal lockup sets `LiteVerify` at `x="292"` `y="148"` with `font-size="84"` and `letter-spacing="-1.8"` in a `740 x 240` viewBox, and the stacked lockup sets the name at `x="220"` `y="314"` with `font-size="72"` and `letter-spacing="-1.5"` in a `440 x 340` viewBox.

## Logo Files

All canonical SVG files are in `logo/` and PNG renders in `logo/png/`. PNG files of the mark and lockups have transparent backgrounds; icons and avatars are full navy squares.

| File | Use |
|---|---|
| `mark-on-dark.svg`, `mark-on-light.svg` | The mark alone |
| `mark-mono-white.svg`, `mark-mono-navy.svg` | The mark in one colour |
| `mark-small-on-dark.svg`, `mark-small-on-light.svg` | The mark alone in the heavier cut for 48 pixels and below |
| `lockup-on-dark.svg`, `lockup-on-light.svg` | Mark and name side by side: documents, slides, website footers |
| `lockup-mono-white.svg`, `lockup-mono-navy.svg` | Lockups in one colour |
| `lockup-stacked-on-dark.svg`, `lockup-stacked-on-light.svg` | Mark over the name, for square or centred placements |
| `lockup-stacked-mono-white.svg`, `lockup-stacked-mono-navy.svg` | Stacked lockups in one colour |
| `icon.svg` | App icon: the mark on a navy square |
| `icon-rounded.svg` | App icon on a rounded navy square |
| `icon-small.svg`, `icon-rounded-small.svg` | The heavier cut for 48 pixels and below |
| `avatar.svg` | The mark on navy with extra margin, safe for circular crops |
| `favicon.ico` | 16, 32, and 48 pixel favicon |

The PNG renders in `logo/png/` are `icon-16.png`, `icon-32.png`, `icon-48.png`, `icon-128.png`, `icon-180.png`, `icon-192.png`, `icon-512.png`, `icon-1024.png`, `avatar-400.png`, `avatar-500.png`, `mark-on-dark-512.png`, `mark-on-light-512.png`, `mark-mono-white-512.png`, `mark-mono-navy-512.png`, `lockup-on-dark-96h.png`, `lockup-on-dark-480h.png`, `lockup-on-light-96h.png`, `lockup-on-light-480h.png`, `lockup-mono-white-96h.png`, `lockup-mono-white-480h.png`, `lockup-mono-navy-96h.png`, `lockup-mono-navy-480h.png`, `lockup-stacked-on-dark-1024w.png`, `lockup-stacked-on-light-1024w.png`, `lockup-stacked-mono-white-1024w.png`, and `lockup-stacked-mono-navy-1024w.png`.

## Social Images

In `social/`, both images are on navy:

| File | Use |
|---|---|
| `og-1200x630.png` | Link previews (Open Graph) |
| `github-social-preview-1280x640.png` | GitHub repository social preview |

## Profile Pictures

| Platform | File |
|---|---|
| GitHub organisation avatar | `logo/png/icon-512.png` |
| NuGet package icon | `logo/png/icon-128.png` |
| X profile picture (circular) | `logo/png/avatar-400.png` |
| Apple touch icon | `logo/png/icon-180.png` |
| Android and web app icons | `logo/png/icon-192.png`, `logo/png/icon-512.png` |

## Company Lockups

In `litenova/`, horizontal lockups for [LiteNova Solutions](https://www.litenova.solutions) are provided for README and documentation footers:

| File | Use |
|---|---|
| `litenova/lockup-on-dark-480h.png` | LiteNova Solutions horizontal lockup for dark backgrounds |
| `litenova/lockup-on-light-480h.png` | LiteNova Solutions horizontal lockup for light backgrounds |

## README Visuals

In `readme/`, dark and light 2x PNG charts and diagrams are provided for GitHub and NuGet.org README rendering:

| File | Use |
|---|---|
| `readme/performance-on-dark.png`, `readme/performance-on-light.png` | JIT vs. NativeAOT and 150-table PostgreSQL 18 measured benchmark charts |
| `readme/architecture-on-dark.png`, `readme/architecture-on-light.png` | Compile-time manifest, core runner, and opt-in adapter architecture diagram |

## Source Assets

The canonical SVG files under `logo/` are the sources for the PNG renders, `favicon.ico`, and social banners. Keep all derived assets synchronized whenever the mark changes.
