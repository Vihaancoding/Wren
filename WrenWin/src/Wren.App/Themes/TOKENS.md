# Wren design tokens

Colours: `#AARRGGBB`; grey = round(white*255), alpha = round(opacity*255). Source: `Wren/Support/DesignSystem.swift`. XAML keys: `WrenColor.<name>` / `WrenBrush.<name>`.

| Name | Light | Dark | Swift line |
|---|---|---|---|
| content | #FFFFFFFF (w1 a1) | #FF222222 (w0.135 a1) | 98 |
| floating | #FFFEFEFE (w0.995 a1) | #FF2B2B2B (w0.17 a1) | 99 |
| floatingEdge | #24000000 (w0 a0.14) | #24FFFFFF (w1 a0.14) | 102 |
| textPrimary | #FF1F1F1F (w0.12 a1) | #FFEDEDED (w0.93 a1) | 103 |
| rowText | #FF383838 (w0.22 a1) | #FFD6D6D6 (w0.84 a1) | 105 |
| textSecondary | #FF616161 (w0.38 a1) | #FFA8A8A8 (w0.66 a1) | 108 |
| textTertiary | #FF808080 (w0.50 a1) | #FF8C8C8C (w0.55 a1) | 109 |
| itemSelected | #13000000 (w0 a0.075) | #1AFFFFFF (w1 a0.10) | 110 |
| itemHover | #0A000000 (w0 a0.04) | #0EFFFFFF (w1 a0.055) | 111 |
| fill | #0D000000 (w0 a0.05) | #12FFFFFF (w1 a0.07) | 112 |
| hairline | #14000000 (w0 a0.08) | #14FFFFFF (w1 a0.08) | 113 |
| shadow | #14000000 (w0 a0.08) | #59000000 (w0 a0.35) | 114 |
| sidebarPill | #6BFFFFFF (w1 a0.42) | #17FFFFFF (w1 a0.09) | 117 |
| sidebarTile | #57FFFFFF (w1 a0.34) | #12FFFFFF (w1 a0.07) | 118 |
| sidebarTileHover | #80FFFFFF (w1 a0.50) | #1CFFFFFF (w1 a0.11) | 119 |
| sidebarActive | #B8FFFFFF (w1 a0.72) | #24FFFFFF (w1 a0.14) | 120 |
| sidebarHover | #47FFFFFF (w1 a0.28) | #0FFFFFFF (w1 a0.06) | 121 |
| selectionRing | #47000000 (w0 a0.28) | #57FFFFFF (w1 a0.34) | 123 |
| sidebarDivider | #17000000 (w0 a0.09) | #17FFFFFF (w1 a0.09) | 124 |
| placeholder | #FF4D4D4D (w0.30 a1) | #FFBDBDBD (w0.74 a1) | 126 |
| iconDisabled | #FFA8A8A8 (w0.66 a1) | #FF666666 (w0.40 a1) | 128 |
| notification | #FFF54545 (rgb(.96,.27,.27)) | #FFF54545 (same (non-dynamic)) | 129 |
| privateTint | #FF544FC7 (rgb(.33,.31,.78)) | #FFA8A6FF (rgb(.66,.65,1.0)) | 132 |
| privateWash | #1A544FC7 (rgb(.33,.31,.78) a0.10) | #2E8C8AFA (rgb(.55,.54,.98) a0.18) | 135 |

## Non-colour (XAML keys `Wren.<name>`, see Tokens.xaml)

| Group | Values | Swift lines |
|---|---|---|
| Spacing | xxs 4, xs 8, sm 12, md 16, lg 20, xl 24, xxl 32, xxxl 40 | 8-17 |
| Radius | control 6, item 8, panel 12, floating 16 | 21-26 |
| Icon | toolbar 13, inline 12, micro 9 | 30-37 |
| Sidebar | width 264 (224-420), row 36, rowSpacing 2, gap 10, rowPadding 10, pill 34/r10, tile 44/r10, 2 cols, favorites 96-134 (0.24 of height), favicon 16, tileFavicon 20, iconButton 28, pillButton 26 | 41-73 |
| Font sizes | largeTitle 30 SemiBold, title 17 Medium, sectionHeader 11 SemiBold, row 13 Normal, rowEmphasized 13 Medium, body 13 Normal, secondary 11.5 Normal, input 19 Normal, shortcut 11 Medium, tabTitle 13 Normal, tabTitleSelected 13 Medium, spaceHeader 13 SemiBold, address 13 Medium, sidebarSecondary 12 Normal, sidebarAction 11.5 Normal | 75-93 |
| Tint | topLight .26, bottomLight .10, topDark .38, bottomDark .16, saturation .9, shadeDark .20 | 146-156 |
| Border | hairline 0.5, ring 1 | 202-207 |
| Floating shadow | radius 24, y 8, opacity .08 light / .35 dark | 311-323, 114 |
| Motion | hover 120ms, quick 160, standard 220, space 300, surface 180, tint 300 (easeOut 0,0 .58,1 / easeInOut .42,0 .58,1) | 188-198 |
