# Trial of the Sekhemas

Open **Sekhemas** in Waymark. The desktop workspace and in-game planner use the same local setup for your character and selected league. If you have not selected a league, the character's automatic league setting shares one trial until you choose a specific league.

## Try it in a minute

1. On an empty **Floor**, choose **Try example floor**. Click the Merchant in C4 and choose **Target**. The branch through Ritual goes dim because it bypasses the Merchant.
2. Select the upper room B4 and choose **Avoid**. The route now goes through B8. Lock the floor to see which rooms every remaining path needs. Avoid B8 as well to see the blocked route. Undo that change.
3. Choose **Room reference**. Search for *crystals*, select Escape and read its objective. With a room selected, add or remove a tag. Tags describe the room and have no effect on path selection.
4. Unlock the example floor and choose **Clear** to remove it. The example uses only the selected empty floor. **New trial** clears all four maps and their undo histories after confirmation. The relic setup stays.

Use **Replay tour** on the active tab to get the steps again, including during scan review. **Next** advances the guide. **Skip all tours** disables automatic guidance. F2 and F3 are defaults. If you already assigned a shortcut, check Settings or the hints at the bottom of the workspace.

## Plan a real floor

- With the full floor visible in PoE2, press **F3**. The large planner opens over the game. Desktop users can load a full landscape screenshot. The planner works from one frozen frame. It never clicks rooms.
- Verify the header, select the correct floor and check the suggested outlines. If colours differ, use **Pick room** on a bright room border and **Pick path** on a narrow connector. **Mask** previews the matched pixels. A sample is saved for that screen size when you confirm a floor.
- Use **Use detected map** and check the confirmation before replacing a saved map. **Trace manually** starts with a blank graph over the picture. **Cancel scan** leaves the saved layout alone. A close match preserves your tags, route and confirmed or rejected connections. A changed layout needs a fresh review.
- Select a room to confirm or reject its outgoing dashed paths. **Preview guesses** includes those paths for planning. **Confirm paths** accepts all remaining dashed links after a separate check. Toggle **Picture** to switch between the scan and a fitted schematic. The picture lasts only while editing.
- Use **Add room**, **Move**, **Remove** and **Link** to correct omissions. Link to a room to the right. Linking to a confirmed neighbour again disconnects it. Use the arrow keys while a room has focus to move between rooms.
- Mark your position with **Current**. Mark a desired destination with **Target** and any unwanted rooms with **Avoid**. The green routes respect all three. With no visible exit, the map reports reachability only. The count is distinct downstream rooms, so branches that merge share the same destination.
- Verify entrances and exits before **Lock floor**. A locked map opens directly with F3. Unlock before scanning again. Required rooms appear only for a locked layout with known exits and no unresolved links. They depend on the layout and your selections.
- **Esc** dismisses the active guide, confirmation, placement or scan before closing the planner. **Close** leaves the game untouched. The planner also closes when you switch apps or change the game window bounds.

## Check relics

1. Choose **Relics**. Set **Altar** or **Inventory open** to match the position in game. Use **Edit locked cells** to mark unavailable cells, then turn it off.
2. Hover an identified relic and press **F2** for one advanced item copy. Or use **Paste relic** with copied English text. Check the proposed footprint or choose the top-left cell. Choose **Place relic**. Review any conflicts before replacing a relic.
3. Repeat for the other relics. A multi-cell relic counts once. Click any occupied cell to see the original effects, move the item or remove it. Listed totals are uncapped. Unknown lines stay on the individual relic.
4. Select one or two totals. A and B identify the contributing relics. **Any** shows either effect and **Both** requires both on the same item. Copy a phrase for a manual locker search. Check partial matches against the whole modifier.

## Data and verification

Waymark stores the board, four floors, current floor and accepted colour samples under `%LOCALAPPDATA%\Poe2BuildSync\Trials`. Screenshots stay in memory. Up to 50 edits per floor and 50 altar edits can be undone during the session.

The scanner starts with the keyboard and mouse layout from [Exile UI's PoE2 branch](https://github.com/Lailloken/Exile-UI/blob/70709745a98eb0388ba963413ddf69607ef3586b/modules/sanctum.ahk#L65-L78). Seven columns contain rooms. The final destination in the [reference scanner](https://github.com/Lailloken/Exile-UI/blob/70709745a98eb0388ba963413ddf69607ef3586b/modules/sanctum.ahk#L763-L767) is represented by marking last-column rooms as exits. Recognition is provisional. The player verifies the header, floor number, placement, room types and links. Real map and altar alignment still need verification on a live trial. English room hints use the [trial guide](https://allthings.how/path-of-exile-2-trial-of-the-sekhemas/) and [PoE2 Wiki](https://www.poe2wiki.net/wiki/Trial_of_the_Sekhemas). Check current effects and costs in the game.
