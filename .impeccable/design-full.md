---
name: "Waymark"
description: "PoE2 companion for Windows desktop and in-game overlays"
colors:
  primary: "#EFC484"
  bronze: "#806240"
  charcoal: "#151514"
  panel: "#23221F"
  field: "#10100F"
  line: "#3A3833"
  text: "#F0ECE5"
  muted: "#BEBBB5"
  success: "#96DBAB"
  pending: "#FFC477"
  danger: "#FF9892"
  on-gold: "#241906"
typography:
  display:
    fontFamily: "Georgia"
    fontSize: "24px"
    fontWeight: 400
  title:
    fontFamily: "Georgia"
    fontSize: "20px"
    fontWeight: 400
  body:
    fontFamily: "Segoe UI"
    fontSize: "14px"
    fontWeight: 400
  tab:
    fontFamily: "Segoe UI"
    fontSize: "15px"
    fontWeight: 600
  label:
    fontFamily: "Segoe UI"
    fontSize: "13px"
    fontWeight: 400
rounded:
  control: "4px"
  guide: "6px"
spacing:
  small: "8px"
  medium: "12px"
  large: "16px"
components:
  button-primary:
    backgroundColor: "{colors.primary}"
    textColor: "{colors.on-gold}"
    rounded: "{rounded.control}"
    padding: "7px 16px"
    typography: "{typography.body}"
  button-secondary:
    backgroundColor: "{colors.panel}"
    textColor: "{colors.text}"
    rounded: "{rounded.control}"
    padding: "7px 16px"
    typography: "{typography.body}"
  button-danger:
    textColor: "{colors.danger}"
    rounded: "{rounded.control}"
    padding: "7px 16px"
    typography: "{typography.body}"
  text-input:
    backgroundColor: "{colors.field}"
    textColor: "{colors.text}"
    padding: "8px 10px"
    typography: "{typography.body}"
  page-tab:
    textColor: "{colors.muted}"
    padding: "15px 12px"
    typography: "{typography.tab}"
  page-tab-selected:
    textColor: "{colors.primary}"
  guide-card:
    width: "368px"
    padding: "14px 16px 12px"
    rounded: "{rounded.guide}"
    textColor: "{colors.text}"
---

# Design System: Waymark

## Overview

**Creative North Star: "Sanctum"**

Keep the item, its price and the next decision easy to find against a moving game scene. A restrained bronze frame separates the overlay from the game. Charcoal surfaces keep visual weight low, and gold points to the action or selection that matters now.

A player should be able to change a filter, check the last listings and start another search without losing their place. Keep the primary action in view as details expand. Use the same names, control states and evidence cues on desktop and in game.

**Key Characteristics:**

- A compact desktop workspace with a persistent sidebar.
- Overlays sized for their task, from a narrow item inspection to a large floor map.
- Legible modifiers, aligned values and persistent action controls.

## Colors

The values above describe the default Sanctum theme. Bind WPF elements to shared brushes in `App.xaml` so they respond to changes in Settings. `MainWindow.Launcher.cs` defines Sanctum, Jade and Moonstone accents. `MainWindow.Guidance.cs` applies contrast and density preferences.

### Primary

- **Sanctum gold** marks the main action, focused fields and the selected tab. Use dark umber for text on filled gold.
- **Bronze** frames the work area and separates the guide from the dimmed view.

### Secondary

- **Jade green** accompanies confirmed matches and viable paths. **Amber** indicates a caveat or pending review. **Coral** marks conflicts and destructive actions.
- Item rarity, modifier source and roll quality retain their own game-specific cues. Keep a text label or icon with each state.

### Neutral

Use charcoal for the working surface, warm slate for the reference panel and ink for fields. Use parchment for values, stone for supporting copy and pewter for dividers.

## Typography

Use WPF device-independent units. The token sizes describe the default scale. Honor scale changes in the host.

### Hierarchy

- **Display and titles** use Georgia. The wordmark and major headings use 24, Price Check uses 22, guide headings use 21 and item names use 20.
- **Working text** uses Segoe UI. Desktop text starts at 15. Buttons and inputs use 14, tab labels use 15 semibold and supporting text uses 13. Keep 17 for tooltips and larger detail labels where the view calls for it.
- **Icons** use Segoe Fluent Icons or Segoe MDL2 Assets. Keep hotkeys legible in text and add an accessible name to icon-only controls.

## Layout

Use the left sidebar in `MainWindow.xaml` for desktop navigation. Keep the active character or league near the content it affects. Use a horizontal toolbar for the main overlay and compact navigation in narrow tools. Preserve the bronze outer frame and right-aligned close control. Respect per-monitor placement. On resizable overlays, keep the corner handles and the move handle's right-click reset available.

### Price Check

Use the 42/58 filter and listing split in `PriceCheckView.xaml`. The filter column starts at 380 units. Place the item summary above collapsed More filters. Keep the action bar docked below both scrolling regions. Mark previous results when filters change, and use the centered loader for a pending search.

### Crafting

Offer Resume when a project exists, plus scan, plan from scratch, build import and paste. Group goal tiers by stat. The route starts with the player's budget, currency and league, followed by the market line. Present one recommendation with its next step, one key figure and an action. Show alternatives as expandable rows.

Put odds sources, exclusions and the unlucky case under Details. Keep perfect-roll routes under All routes. The guide focuses on one action, its preconditions and its risk. Keep simulations separate from the current item and show data limits in the footer. Preserve the project and route through reviews. Keep confirmed spend separate from estimates. Project deletion belongs under Manage with named confirmation.

## Elevation & Depth

Use surface tones, thin borders and dividers for depth. Keep ordinary working panels flat. For guided tours, dim the surrounding interface, leave the control readable and position the guide beside it. Honor reduced motion when fading the guide in.

## Shapes

Use a one-unit border and four-unit corner radius on shared buttons. Inputs have a two-unit chamfer. The tool wheel leaves visible gaps between sectors and around its center. The guide card and focus outline use six-unit corners.

## Components

### Buttons and text fields

Use `PrimaryButton` for the next action, the shared button for secondary actions and `DangerButton` for destructive controls. Normal padding is 16 horizontally and 7 vertically. Compact padding is 10 and 4. A white overlay brightens hover by 10% and press by 20%. Disabled controls use 45% opacity. Preserve focus indication and rich content for icons and stacked labels.

Fields use horizontal padding of 10 and vertical padding of 8. Give focused fields a gold stroke. Price Check's Min and Max values drag independently and remain editable by keyboard. Place validation feedback with the affected filter and provide a recovery action.

### Navigation and tool wheel

`WaymarkNav` uses an icon, a label and a two-unit leading rule on selection. A local `NavButton` tab uses a two-unit underline and a gold label. Wheel sectors draw their own boundaries. Keep the center separate from the sectors.

### Items and listings

Place the item image on the right of each result, with sockets and runes when present. Keep the price, currency, seller and listing age together. Stack modifiers vertically, separate implicit, augment and affix groups, retain source-specific backgrounds and show discreet prefix or suffix markers. Show quality projections beside current defenses and identify estimates.

### Tablets, relics and routes

Tablet tiles pair artwork with status. A running scan uses a clockwise green border with a fading tail. Hover dims the whole tile and centers the leading combinations. In the trial planner use one outline per relic, A and B labels for the locator, and a visible collision preview. Distinguish dashed suggestions from confirmed paths. Keep room details beside the map.

### Guided tours

`Spotlight.xaml` uses a 368-unit card with a two-unit focus ring around the selected control. Explain the action and why it matters. Next follows the flow. Back, Skip this tour, Skip all tours and replay keep the player in control. Practice actions leave live data untouched.

## Do's and Don'ts

### Do:

- **Do** pair a state color with a label or symbol and keep the affected value beside it.
- **Do** keep Search listings and its Enter shortcut accessible while the two columns scroll.
- **Do** check narrow and wide WPF renders with the default and compact settings.

### Don't:

- **Don't** clear listings while a player edits filters or hide the current item behind a loader.
- **Don't** remove the affix markers, socket and rune information, seller age or source colors from a compact view.
- **Don't** use an HTML preview as the only evidence of WPF layout or keyboard behavior.
