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

<!-- impeccable:design-map -->
Name: Waymark
Colors: primary: primary #EFC484; secondary: bronze #806240; tertiary: success #96DBAB; neutral: charcoal #151514; tertiary: pending #FFC477; tertiary: danger #FF9892; neutral: panel #23221F (+5 more in the sidecar)
Fonts: Georgia (display, title); Segoe UI (body, tab, label)
Type sizes: display 24px, title 20px, body 14px, tab 15px, label 13px
Spacing: small 8px, medium 12px, large 16px
Radius: control 4px, guide 6px
North Star: "Sanctum"
Don't:
- Don't clear listings while a player edits filters or hide the current item behind a loader.
- Don't remove the affix markers, socket and rune information, seller age or source colors from a compact view.
- Don't use an HTML preview as the only evidence of WPF layout or keyboard behavior.
Do:
- Do pair a state color with a label or symbol and keep the affected value beside it.
- Do keep Search listings and its Enter shortcut accessible while the two columns scroll.
- Do check narrow and wide WPF renders with the default and compact settings.
Components (8): Items and listings, Guided tours, Primary button, Secondary button, Danger button, Filter field, Page tabs, Guided tour
Map: App.xaml
Map: MainWindow.Launcher.cs
Map: MainWindow.Guidance.cs
Map: MainWindow.xaml
Map: PriceCheckView.xaml
Map: Spotlight.xaml
Full: .impeccable/design-full.md (read a section when you need its detail)
