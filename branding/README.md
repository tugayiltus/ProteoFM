# Brand

`brand.json` is the only source of the product name, the descriptions, the owner and the repository address.
`web/src/shell/brand.test.ts` compares its users with it (ADR-0014). Until a logo is approved, every surface shows the
name as text, and `approvedAssets` stays empty.

## Three directions for the logo

All three are original drafts, not approved, and drawn with one line weight on a 64 × 64 grid. They work in one color.
Checked by eye at 64 and 16 px on light, dark and black. No trademark search has been made.

| | A, closed loop | B, floors | C, site |
| --- | --- | --- | --- |
| File | `drafts/a-closed-loop.svg` | `drafts/b-floors.svg` | `drafts/c-site.svg` |
| Idea | An open circle that a check mark closes: from the request to the verified repair | The letter P as a building with a ground line | A place on the map with a check mark: work at many sites |
| Strength | Says what the product promises | Carries the initial, easy to tell apart in a tab | Understood at once |
| Weakness | Check marks are common in software | Says less about the work | Map pins are very common, looks like a navigation app |
| Lettering | Semibold sans serif, name to the right | Same | Same |

Common rules of the drafts:

- **Color:** `#0B5D4E` on white (contrast 7.81:1), `#5FD4B8` on `#101418` (10.21:1), or one color, black or white.
- **Proportion:** the symbol is as high as 1.5 times the capital letters of the name.
- **Space:** at least a quarter of the height of the symbol on every side.
- **Small size:** below 24 px the symbol alone, without the name. Not below 16 px.

Preference: **A**. It is the only one that shows the promise of the product. The choice is up to the owner. After it, the
final drawing, the favicon and the app icons follow, and the paths go into `approvedAssets`.

A mark that an organization uploads later belongs to that organization only and never replaces this file.
