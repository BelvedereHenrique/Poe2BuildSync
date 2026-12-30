# Waymark Campaign

Use **Campaign → Route** on desktop or **F1** while PoE2 has focus. Check Settings for your assigned key if F1 is already in use. The compact panel hides when you switch apps. Hiding it leaves tracking and timing running. **Replay tour** works even if automatic tours are off.

## Try it without a log

1. Read the objective and destination. **Next** confirms a step. **Back** and selecting a row preview the route. **Return to live** takes you back without rewinding time.
2. Open **Sync** and choose an area. For towns, use the surrounding instructions to identify the right visit. Confirm to jump. **Undo** restores the route position and step flags before the next advance. It keeps elapsed time, already closed splits and the latest log position.
3. **Skip** leaves an unresolved step. Check required tasks in any order before using Next. Optional tasks can be reviewed and changed under **Tracking**. League start shows all categories. Repeat run hides loot and league tasks.
4. Use **Start timer** to begin at the current act. **Splits** lets you pause, correct active seconds, and export run history as CSV. Use **Finish run** on the last objective. **New run** archives the attempt.

## Follow your character

1. Under **Tracking** enter the exact in-game character name. Assigning a name to an unnamed run keeps your place. Rename preserves the existing run. Switching characters lets you return to a separate guide, draft and checkpoint.
2. Enter your level if you want an XP estimate. Clear the field to remove it. Entering a group name shares confirmed league rewards with other profiles in that group on this PC using the same guide in that league. Without a group or explicit league, claims stay with the profile.
3. Choose the active PoE2 installation’s **logs\\Client.txt** and confirm the current character. This connection reads new complete lines locally, starting at the end of the file. It does not import historical progress. Use Sync to establish your starting point.
4. Enter the next area shown on the route. Only an expected transition advances the guide. Quest rewards are never inferred from an area change. If a level conflicts with your manual entry, check it in Tracking. Switching game characters requires a new confirmation. Reconnect after reopening Waymark.
5. To time a new character, connect before entering the first area and press **Start on entry** in Splits. A user pause stays paused. A login transition or an optional hideout pause can resume when a known campaign area returns with the correct character. Closing Waymark pauses time. After interruption check the saved checkpoint and adjust the timer if needed.

**Disconnect and forget** removes the saved log path and cursor. The local campaign file is stored in %LOCALAPPDATA%\\Poe2BuildSync\\Campaign. It contains character names, optional group names, the selected path, file position, progress, guides and times. It excludes chat and raw log lines.

## Write a guide

The editor starts with an editable copy of the active route. Reset the draft or import a Waymark format 1 JSON guide. Edit the act, current area, objective and hint. The following step sets the destination. Use manual confirmation for quests, repeated visits to the same area, or instructions that require checking the game. Required tasks block automatic and manual completion until checked. A guide can have up to 400 ordered steps and 12 tasks per step.

Edits are saved to a separate draft. Review the starting point before activation. Waymark matches the current step ID when available and otherwise proposes the selected draft step. Activation archives the previous attempt. Export only includes the authored guide and attribution. Avoid writing personal details in the guide itself.

## Reference and limits

The bundled English route adapts [Exile UI’s campaign data](../THIRD-PARTY-NOTICES.md#campaign) into a single path with 122 steps across six acts. Optional stops and later acts need in-game verification. The game log can report area changes without identifying the character, so the connection relies on your confirmation. Log formats and game patches can change. If an event is missed, use Next or Sync.

Estimated XP uses the PoE2 branch of Exile UI’s level tracker at revision 7070974. For level L the full band extends from L to L + 3 + floor(L/16). The reference multiplier is max(0.01, ((L+5)/(L+5+d^2.5))^1.3), where d is distance outside that band. This is a relative estimate. The author’s recommended levels and the fallback area levels come from the guide. Neither measures earned XP.

Run history uses monotonic active time with 15-second checkpoints. UTC dates and milliseconds in CSV allow comparison across locales. Missing splits stay blank. Best act times use finished runs with the same route revision, start act and hideout rule, excluding corrected or skipped attempts.
