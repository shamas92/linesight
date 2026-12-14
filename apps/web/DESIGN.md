# ProcessLens web design — Cleanroom Light

Operate-mode operator dashboard. Quiet chrome, one bright moment: the SPC chart.
All data shown is synthetic and labelled as such.

## Tokens

Raw values live in the `:root` block of `src/styles.css`; components use the
semantic aliases (`--bg`, `--panel`, `--text`, `--muted`, `--border`,
`--action`, `--focus`). No raw hex outside the token block.

| Token | Value | Use |
|---|---|---|
| `--paper` | `#f7f7f4` | page background, warm off-white |
| `--surface` | `#ffffff` | panels, controls |
| `--ink` | `#1c1d1f` | primary text |
| `--ink-2` | `#5f646b` | secondary text |
| `--ink-3` | `#7a7f87` | faint text, axis labels |
| `--line` | `#e2e2dc` | hairline borders |
| `--line-strong` | `#d4d4cc` | control borders |
| `--accent` | `#2456d6` | the one accent: chart line, primary action, focus ring, selection |
| `--ok` / `--warn` / `--bad` | `#247a45` / `#9a6206` / `#b42318` | status only, always with a word, never colour alone |

Status soft backgrounds (`--ok-soft`, `--warn-soft`, `--bad-soft`,
`--accent-soft`) pair with their ink colour for pills and notices.

## Type

System stack (Inter first when present), no webfont fetch. Sentence case
everywhere; no eyebrows or tracked uppercase labels — headings carry the
hierarchy. Roles: page title 32–46px/650, section heading 20px/650, body
14.5–16px, small/meta 12.5–13.5px in `--muted`. Data uses tabular numerals.

## Spacing and shape

4px grid; common steps 4/8/12/16/20/24/32/40. Panels radius 16–18px,
controls 8px, segmented control 10px with 7px segments, pills only for small
status. One soft shadow, on the main chart panel only. Depth otherwise comes
from hairlines and surface steps.

## Layout

First viewport: slim topbar (brand; synthetic badge, data source, sign-in),
compact title row with inline summary stats as quiet text, one toolbar row
(filters, scenario segmented control, exports), then the main panel — SPC
chart left as the largest element, equipment status list right. Below:
drill-down, alerts table with acknowledgement, audit trail list.
Mobile (390px) stacks in reading order; stats become a 2×2 grid; the alerts
table scrolls horizontally; tap targets are at least 40px.

## Components

- Buttons: secondary white with hairline border; one primary accent button
  per form. Press moves 1px; hover darkens border/surface.
- Equipment rows: status dot + code + meta + status word + yield; the whole
  row is the filter button, `aria-pressed` shows selection.
- Chart: accent line, white points with accent stroke, red dashed control
  limits with UCL/LCL labels, dotted centre line, faint control band,
  out-of-control points filled red. Range buttons (Last 30 / Last 60 / All),
  hover/tap/keyboard tooltip on points (arrow keys move between points),
  diamond alert markers that open the alert detail, and a plain summary line.
- Live switch: Live/Paused toggle with a dot (soft green when live) and
  "Updated Xs ago" text. Demo mode adds a point every few seconds; API mode
  refreshes quietly. Paused by default when the user prefers reduced motion.
- Alert detail: modal dialog from the alert row or its Details button; what
  happened, nearby measurements, other alerts for the tool, Mark as seen.
  Escape closes and focus returns to the button that opened it.
- Notices: soft status background with matching ink; errors use
  `role="alert"`, status messages `role="status"`.
- Focus: 3px accent outline, offset 2px, on every interactive element.
- Motion: 150ms colour/background transitions with
  `cubic-bezier(0.16, 1, 0.3, 1)`; the only loop is the soft live dot;
  `prefers-reduced-motion` disables transitions, the dot pulse and smooth
  scroll, and live updates start paused.

## Do / don't

Do: keep chrome quiet so the chart carries the colour; label synthetic data
prominently; pair every status colour with its word; keep acknowledgement
one click from the alert row.

Don't: gradients, glows, glass, gradient text, neon on dark, uppercase
tracked labels, KPI card grids, marketing heroes, emoji icons, or a second
accent colour.
