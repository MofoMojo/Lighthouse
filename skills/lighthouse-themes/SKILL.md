---
name: lighthouse-themes
description: Create or import custom color-theory themes for Lighthouse in Documents\Lighthouse\themes.json.
---

# Skill: Lighthouse Theme Authoring

Use this skill when generating or importing custom app-wide color themes for Lighthouse.

## File Location
`<Documents>\Lighthouse\themes.json` — a JSON array of `AppTheme` objects.
Active theme name is stored in `<Documents>\Lighthouse\settings.json` under `"Theme"`.

## Theme JSON Schema
```json
[
  {
    "Name": "Forest Analogous Night",
    "IsDark": true,
    "IsCustom": true,
    "Harmony": 2,
    "BaseHue": 152.0,
    "SurfaceHex": "#141F1A",
    "SidebarHex": "#0E1612",
    "CardHex": "#1E2E27",
    "SubtleHex": "#283D34",
    "InputHex": "#121C17",
    "BorderHex": "#354F44",
    "TextPrimaryHex": "#F0F5F2",
    "TextMutedHex": "#96ACA1",
    "AccentHex": "#3AD08C",
    "AccentSecondaryHex": "#3AB3D0",
    "SuccessHex": "#16A34A",
    "WarningHex": "#D97706",
    "DangerHex": "#DC2626"
  }
]
```

## Color Theory Guidelines (60-30-10 Rule)
- **60% Neutral Surfaces:** `SurfaceHex`, `SidebarHex`, `CardHex`, `SubtleHex`, `InputHex`, `BorderHex`. Tint dark surfaces subtly with `BaseHue` (avoid pure `#000000`).
- **30% Primary Accent:** `AccentHex` (used for active navigation, primary buttons, hover highlights, and focus borders).
- **10% Secondary Accent:** `AccentSecondaryHex` (derived from `Harmony`).
- **Harmony Enum:** `1` = Monochromatic, `2` = Analogous, `3` = Complementary, `4` = SplitComplementary, `5` = Triadic, `6` = Tetradic.
- Ensure strong contrast between `TextPrimaryHex` and `CardHex` / `SurfaceHex`.
