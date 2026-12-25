# Benilla catch-up: the ranked list

Written 2026-12-23. Compares MSUIClient with Benilla `0202516e` (2026-12-22). Our last baseline was Benilla `6356bc8f`
(2026-08-31). All 1,054 commits since then were triaged, plus a separate check for whole features we never had.
334 raw findings merge into **290**.

**Scope (Nico, 2026-12-23):** gameplay, movement and look. Keep our own C# windows: no FrameXML, Lua or addon parity.
Everything here must also work while possessing a bot, where that makes sense. Client and Core edits, deploys and restarts
are allowed for this work. Command View, possession, Creator Mode and the Macro Book stay as they are.

**How sure is this?** The findings come from reading code; none has been reproduced in game. Rows marked `2x` were
read a second time by the lead. Reproduce each problem before fixing it, and prove the fix the way its `verify` field says.
Server statements were read from a September copy of the Core source: check them against the live tree first.

**Progress (from 2026-12-24):** Nico approved the whole list. `Done` says what became of each row in the working tree;
`benilla-catchup/status.jsonl` has the change, the check that proves it, the live test and the known risk per id. "fixed" means
proven offline; "seen in game" is added only after a live test. 04-02 (tutorial tips) is left out on purpose.

**Evidence:** `benilla-catchup/findings.jsonl` holds the file and line on both sides, the proposed fix and the test for
every id. `benilla-catchup/commits.tsv` says what became of every Benilla commit. The clone is `Desktop/benilla`.

Impact: 5 critical, 4 most players notice, 3 noticeable, 2 occasional, 1 trivia. Size: S under about 150 lines, M under about 600, L more.

| Package | Findings | Impact 4-5 | Large |
|---|---:|---:|---:|
| 1. Broken now: fix first | 13 | 13 | 0 |
| 2. Combat, casting and targeting | 24 | 5 | 0 |
| 3. Loot, items, trade and mail | 42 | 8 | 0 |
| 4. Chat, groups and guild | 35 | 5 | 1 |
| 5. Tooltips, bars and HUD | 49 | 6 | 0 |
| 6. Movement and camera | 20 | 3 | 2 |
| 7. Characters and creatures | 27 | 5 | 0 |
| 8. World, sky and light | 15 | 2 | 0 |
| 9. Sound | 10 | 2 | 0 |
| 10. Quests and NPCs | 18 | 1 | 0 |
| 11. Login, loading and robustness | 22 | 0 | 0 |
| 12. Whole features we do not have | 7 | 1 | 4 |
| 13. Needs Nico's decision first | 8 | 1 | 1 |

## Found while testing live (2026-12-24)

Fixed in the same round, not part of the 290 rows. Each has a check in `interface-wire-check` unless marked.

- Raid warnings and boss emotes had no large centre-screen text (`RaidWarning.xml`): `GameLoop.RaidNotices.cs`. Raid warning seen in game.
- Fading text left its black shadow behind: `GameTextLaw.FadeWith`. Seen in game.
- Turning a party into a raid printed "You have invited to join your group." without a name.
- The first line of a quest text touched the title. No own check.
- A loot line for another member was applied to the driven bot and printed twice.
- Party bars emptied when a member left view or the map changed. Seen in game.
- The trainer window opened without a selected skill. Seen in game.
- The talent window's reset button covered "Talent Points". Seen in game. No own check.
- Sitting down ignored 1.12's refusals and left the weapon drawn.
- Warrior stances were drawn as buffs: `SpellInfo.HiddenFromAuraBar`. Seen in game.
- Indoor and city minimap pictures were drawn upside down and loaded behind the scenery: `WmoMinimapProjection.TileCorners`,
  `RunCritical`. Seen in game (after a teleport Ironforge's plan is complete within 9 s).
- A result in the options search opened the page but not the option; it now scrolls there and outlines it. Seen in game. No own check.

**Final build played on 2026-12-24 (Classic realm, Release, plus a short Debug run): no crash and no exception.** Login, all windows,
chat commands, 26 zones and cities, the Stockade, fighting, looting, drinking, vendor, innkeeper, auction house, trainer, guild master,
flight master, death, ghost, swimming, falling, options, party invite, driving a bot. Bank, mail, trade, duels, flights and battle
with a group were played on earlier builds of the same day, not again on the last one.

**Server part, not deployed.** Attack-swing errors, auction replies and nine more replies reach a driven bot's owner only with a
Core patch to `MirrorOwnerPacket`. It is built and was tested on 2026-12-24, but lives only in `~/cand-benilla` on the box
(`mangosd-benilla-2`, md5 `219c3d47`). The Classic world was put back to the raid's `7d46a31e` afterwards. Merge the patch into
`~/vmangos` when the raid can take a new Core, and add the opcodes to `tools/possess-law-check.sh` then.

## 1. Broken now: fix first

| Id | What is wrong today | Impact | Size | Read | Also reported as | Done |
|---|---|---:|---|---|---|---|
| 06-01 | Jumps can be steered and turned in mid-air; the reference locks the direction at take-off | 5 | S | 2x |  | fixed |
| 07-01 | Other players and NPCs always swing, parry and stand ready bare-handed | 5 | S | 2x |  | fixed |
| 09-01 | After the server drops the connection in the world, logging in again is refused until the client is restarted | 5 | S | 2x |  | fixed |
| 01-01 | Using an item that must be applied to another item sends the use with no target | 5 | M | 2x |  | fixed |
| 01-02 | Right-clicking a skinnable corpse only selects it | 4 | S | 2x |  | fixed |
| 02-02 | Pet bar never shows cooldowns during play: no pet global cooldown on a press and no recovery when the pet casts | 4 | S | traced |  | fixed |
| 03-02 | Looting a bind-on-pickup item from a corpse asks for no confirmation | 4 | S | 2x | 12-02 | fixed |
| 03-09 | Dropping an item on a bag button does not put it in that bag | 4 | S | 2x |  | fixed |
| 05-01 | Creatures cut the first corner of every multi-point ground path | 4 | S | 2x |  | fixed |
| 05-05 | The guild window opens by itself whenever a roster arrives | 4 | S | 2x |  | fixed |
| 09-02 | If the connection fails between Enter World and the first world packet, the loading screen stays up for good | 4 | S | traced |  | fixed |
| 02-01 | A trained spell rank replaces the old one on the bar only until relog, because the new slot is never saved | 4 | M | 2x |  | fixed |
| 06-03 | Creatures and bots on server paths are not set onto the ground, so they sink into slopes or float over dips | 4 | M | 2x | 09-19 | fixed |

## 2. Combat, casting and targeting

| Id | What is wrong today | Impact | Size | Read | Also reported as | Done |
|---|---|---:|---|---|---|---|
| 01-05 | An enemy that attacks or casts at you is not selected when you have no target | 4 | S | traced |  | fixed |
| 01-07 | Attacking or casting while seated does not stand you up | 4 | S | traced |  | fixed |
| 01-03 | A friendly or resurrection spell with no usable target never brings up the targeting cursor | 4 | M | 2x |  | fixed |
| 01-04 | Party and raid members who are out of view cannot be selected | 4 | M | 2x |  | fixed |
| 01-08 | Party member buffs and debuffs are received but never shown | 4 | M | 2x |  | fixed |
| 01-10 | Melee range has no allowance for two moving units | 3 | S | traced |  | fixed |
| 01-11 | Attack on a friend, a corpse or with nothing near is silent | 3 | S | traced |  | fixed |
| 01-12 | The client does not check creature type, dead friends or self exclusion before sending a spell | 3 | S | traced |  | fixed |
| 01-13 | A dead player or ghost is not refused before acting | 3 | S | traced |  | fixed, seen in game |
| 01-15 | A cast keeps running after its target dies | 3 | S | traced |  | fixed |
| 08-10 | Aura discs, cages and glows around an object catch the mouse | 3 | S | traced |  | fixed |
| 09-22 | The 'too far away' and 'facing the wrong way' messages appear once instead of repeating | 3 | S | traced |  | fixed, seen in game |
| 09-23 | Harmful spells do not make their victim flinch | 3 | S | traced |  | fixed |
| 09-24 | The same impact effect stacks when several attackers hit one target | 3 | S | traced |  | fixed |
| 11-21 | The attack key ignores a friendly target and picks enemies at any distance | 3 | S | traced |  | fixed |
| 01-14 | Most caster-state refusals and their button greying are missing | 3 | M | traced | 09-21 | fixed |
| 01-16 | Floating combat text drops partial amounts and several words | 3 | M | traced |  | fixed |
| 01-21 | Looting is not refused while mounted, moving or seated | 2 | S | traced |  | fixed |
| 01-29 | A cooldown started by an event does not restart the global cooldown | 2 | S | traced |  | fixed |
| 02-13 | Your own death does not clear your target or close the loot window | 2 | S | likely |  | fixed |
| 06-18 | Clicking a world object from too far away gives no message | 2 | S | traced |  | fixed |
| 01-22 | Game object use has one range and few refusals | 2 | M | traced |  | partly |
| 10-31 | World picking is blocked by a doodad's collision hull, not by what is drawn | 2 | M | unsure |  | fixed |
| 09-26 | The not-selectable rule covers only mouse picking, and it also blocks your own summons | 1 | S | likely |  | fixed |

## 3. Loot, items, trade and mail

| Id | What is wrong today | Impact | Size | Read | Also reported as | Done |
|---|---|---:|---|---|---|---|
| 03-17 | Vendor tooltips are a cut-down version of the item tooltip | 4 | S | traced |  | fixed |
| 03-18 | Bank slots show no stack count, and their tooltip describes a brand-new item | 4 | S | traced |  | fixed |
| 03-23 | Soulbound, quest, conjured and filled-bag items are not refused before trading, mailing or auctioning | 4 | S | traced |  | fixed |
| 03-01 | Loot, item-received and money lines never reach the chat window | 4 | M | 2x |  | fixed, seen in game |
| 03-10 | Shift-click does not link items from bags, the paper doll, bank, vendor, trade, mail, auction or professions | 4 | M | traced |  | fixed |
| 03-22 | A held item cannot be dropped into the trade window or onto a player | 4 | M | traced |  | fixed |
| 03-24 | Enchanting another player's item through the trade window does not work | 4 | M | traced | 09-27 | fixed |
| 03-26 | Auction, NPC and system mail cannot be read | 4 | M | 2x |  | fixed |
| 03-03 | Auto-loot works on corpses only and also asks for rows it cannot take | 3 | S | traced |  | fixed |
| 03-04 | Loot window and target are not tied together | 3 | S | traced |  | fixed |
| 03-07 | A fifth simultaneous loot roll is thrown away | 3 | S | traced |  | fixed |
| 03-11 | Item links ignore the suffix and the enchant | 3 | S | traced |  | fixed |
| 03-14 | Letting go of an item over a window's empty area asks to destroy it | 3 | S | likely |  | fixed |
| 03-20 | Repair: no money check, no sound for one item, and no reputation discount in the price | 3 | S | traced | 01-20 | fixed |
| 03-21 | You cannot buy a stack or a chosen number from a vendor | 3 | S | traced | 11-11 12-07 | fixed |
| 03-25 | Most trade result messages are missing | 3 | S | traced |  | fixed |
| 03-28 | Mail results are not reported | 3 | S | traced |  | fixed, seen in game |
| 03-29 | Auctions you were outbid on disappear from the Bids tab | 3 | S | traced |  | fixed |
| 03-31 | Trainer details describe the teaching spell instead of what you learn | 3 | S | traced |  | fixed |
| 03-33 | Pressing a profession's button again does not close its window | 3 | S | traced |  | fixed |
| 03-34 | Create does nothing, without a reason, when the tool or station is missing | 3 | S | traced |  | fixed |
| 09-06 | Master-loot and shapeshift loot refusals all read 'You can't loot that.' | 3 | S | traced |  | fixed |
| 03-13 | Item locks are per slot with a time limit, and some actions ignore them | 3 | M | traced |  | fixed |
| 03-15 | Recipe tooltips show no product and no reagents, and 'Already known' may miss | 3 | M | traced |  | fixed |
| 03-16 | Item tooltips lack the lock, cooldown, gift and bag-type lines | 3 | M | traced |  | fixed |
| 03-05 | The loot window closes after 1.5 yards of travel instead of when you start to move | 2 | S | traced | 07-09 | fixed |
| 03-06 | Loot refusals use invented text and some codes are missing | 2 | S | traced |  | fixed |
| 03-08 | Group roll chat lines omit the item suffix and can disappear | 2 | S | traced |  | fixed |
| 03-12 | Using an item skips the client's own refusals and the bind-on-use question | 2 | S | traced |  | partly |
| 03-19 | Vendor refusals use invented sentences and no voice line plays | 2 | S | traced |  | fixed |
| 03-35 | Dressing room: second weapon never goes to the off hand, and unwearable items say nothing | 2 | S | traced |  | fixed |
| 03-36 | Worn trinkets show no cooldown on the character window | 2 | S | traced |  | fixed |
| 08-29 | Right-clicking a chest, herb or ore again while opening it sends a second cast | 2 | S | likely |  | fixed |
| 10-23 | Trainers without a talk flag open a menu instead of the trainer window | 2 | S | likely |  | fixed |
| 11-10 | Profession lists sort low items first, and the enchanting button says Create | 2 | S | traced |  | fixed |
| 11-12 | Closing the mailbox closes a backpack that was already open | 2 | S | traced |  | fixed |
| 11-13 | Bag and equipment clicks act on press, and a right-click with a held item is swallowed | 2 | S | traced |  | fixed |
| 03-30 | Auction lists do not age, and small feedback is missing | 2 | M | traced |  | fixed |
| 03-27 | Our client deletes a mail whose time is up when the list arrives | 1 | S | traced |  | fixed |
| 03-32 | Trainer edge cases: wrong failure text, higher ranks not counted, window outlives the service | 1 | S | traced |  | fixed |
| 09-46 | The coin row in the loot window uses three icons and white text | 1 | S | traced |  | fixed |
| 10-27 | Item cursor: wrong refusal text, ammo cannot be unloaded | 1 | S | traced |  | fixed |

## 4. Chat, groups and guild

| Id | What is wrong today | Impact | Size | Read | Also reported as | Done |
|---|---|---:|---|---|---|---|
| 09-03 | Reputation gains, losses and new standings are never written to the chat window | 4 | S | traced |  | fixed |
| 11-06 | The chat window jumps back to the bottom whenever a new line arrives | 4 | S | 2x |  | fixed |
| 11-07 | Chat always reopens on Say, with no recall of sent lines | 4 | S | 2x | 05-03 | fixed |
| 11-19 | Common slash commands are missing, so ordinary macros fail | 4 | M | 2x | 01-06 05-13 12-08 | fixed |
| 12-01 | The Combat Log tab never lists damage, healing, misses, auras or deaths | 4 | L | traced | 01-09 05-02 | fixed, seen in game |
| 05-08 | Party and raid join/leave lines and the join chime are wrong | 3 | S | traced |  | fixed, seen in game |
| 05-09 | The ready check is incomplete: the leader polls himself and gets no result | 3 | S | traced | 09-39 | fixed, seen in game |
| 05-11 | A party member's death prints no line | 3 | S | traced |  | fixed |
| 05-12 | Chat lines show 'Player-1A2B' instead of the sender's name the first time | 3 | S | traced |  | fixed |
| 05-14 | /wave Bob is rejected, and /sit works while running | 3 | S | traced |  | fixed, seen in game |
| 05-15 | Friends are not sorted online first and make no sound when they log in | 3 | S | traced |  | fixed |
| 07-10 | /afk and /dnd give no answer, and moving does not clear AFK | 3 | S | traced | 05-18 | fixed, seen in game |
| 09-05 | Learning a spell, ability or recipe says nothing in chat | 3 | S | traced |  | fixed, seen in game |
| 12-11 | Chat tab filters, colours and font size are lost at every restart, and no extra chat windows can be made | 3 | S | traced |  | fixed |
| 05-10 | Changing the loot method, master looter or threshold prints nothing | 2 | S | traced |  | fixed |
| 05-19 | Refused chat vanishes silently, and leader lines are not marked as such | 2 | S | likely |  | fixed |
| 05-20 | Ignored game masters are silenced, and ignored players' emotes still show | 2 | S | traced |  | fixed |
| 05-22 | Custom channels are lost at logout and left zone channels come back | 2 | S | traced |  | fixed |
| 05-23 | /chatlist prints only a member count | 2 | S | traced |  | fixed, seen in game |
| 05-25 | /who needs exact names and never answers in chat | 2 | S | likely |  | fixed, seen in game |
| 05-26 | %t and %n are sent literally, and drunk characters speak clearly | 2 | S | traced |  | fixed |
| 05-27 | GM tickets show raw result numbers and an open ticket cannot be edited | 2 | S | traced | 12-14 | fixed |
| 08-32 | The who list sorts once, one way, and by hidden ids | 2 | S | traced |  | fixed |
| 09-04 | Falling below Unfriendly does not switch a faction to At War locally | 2 | S | likely |  | fixed |
| 05-21 | Zone channel numbers shift and every border prints left and joined lines | 2 | M | traced |  | fixed, seen in game |
| 05-29 | The tabard designer is blind: no preview, no error text, 70 emblems unreachable | 2 | M | traced |  | fixed |
| 05-31 | The battleground scoreboard is unsorted and hard to reach | 2 | M | traced |  | fixed |
| 01-31 | Logging in dead does not release the body, and a withdrawn invite stays open | 1 | S | traced |  | fixed |
| 02-14 | Server notices that arrive under the loading screen can expire before they are seen | 1 | S | likely |  | fixed |
| 05-24 | Channel moderator and voice changes print nothing | 1 | S | traced |  | fixed |
| 05-32 | Auto-attack stays on after the target is knocked or blinks far away | 1 | S | likely |  | fixed |
| 05-34 | The guild roster order is unstable when a zone or class name is unknown | 1 | S | traced |  | fixed |
| 05-35 | A stat loss at level-up reads as four billion | 1 | S | traced |  | fixed |
| 10-25 | Getting drunk prints no messages and does not lower shown levels | 1 | S | traced |  | fixed |
| 10-30 | Cyrillic chat text shows question marks | 1 | S | likely |  | fixed |

## 5. Tooltips, bars and HUD

| Id | What is wrong today | Impact | Size | Read | Also reported as | Done |
|---|---|---:|---|---|---|---|
| 10-03 | Your own buff tooltips show the spell's cast description instead of the buff's effect text | 4 | S | 2x |  | fixed |
| 10-04 | Spell tooltips show wrong cost and cast cells for next-swing, channeled and all-power spells | 4 | S | 2x |  | fixed |
| 11-02 | Items on the main action bar show only their name and 'Action N' instead of the item tooltip | 4 | S | 2x |  | fixed |
| 02-03 | Action buttons stay bright when the spell or item cannot be used: combat, stealth, reagent, weapon, ammo and control checks are missing | 4 | M | traced |  | fixed |
| 10-02 | The XP bar stays at level 60 and the watched-reputation bar is never drawn in play | 4 | M | 2x |  | fixed |
| 11-05 | Many stock key commands do not exist | 4 | M | 2x | 02-08 12-09 | fixed |
| 02-04 | A macro button shows no usability, range or cooldown for the spell it casts | 3 | S | traced |  | fixed |
| 08-30 | The world map shows no name for neighbouring zones or places when zoomed into a zone | 3 | S | traced |  | fixed |
| 08-31 | The character sheet's Attack line shows swing speed instead of weapon skill | 3 | S | likely |  | fixed |
| 10-06 | Pet spell tooltips are calculated for the owner | 3 | S | traced |  | fixed |
| 10-08 | Locked and gatherable objects show only their name on hover | 3 | S | traced |  | fixed |
| 10-09 | Unit tooltips treat every player as friendly | 3 | S | traced |  | fixed |
| 10-13 | Overhead names show neither PvP rank nor guild | 3 | S | traced | 06-17 | fixed |
| 10-18 | Minimap: no pet dot, no party names, one tooltip at a time, zoom forgotten | 3 | S | traced |  | fixed |
| 10-19 | The world map shows no landmarks | 3 | S | traced |  | fixed |
| 11-01 | The main action bar ignores the right mouse button | 3 | S | traced |  | fixed |
| 11-03 | Action button key labels are long raw key names and overflow the button | 3 | S | traced | 02-10 | fixed |
| 11-04 | A drag starts after 6 pixels, so slightly moving clicks on the bars, pet bar and spellbook become pickups | 3 | S | traced |  | fixed |
| 11-14 | There is no red screen flash at low health and none when you lose control | 3 | S | traced |  | fixed |
| 12-05 | Extra action bars cannot be switched on or off and the choice is never sent to the server | 3 | S | traced |  | fixed |
| 01-19 | Spell tooltip numbers differ from the original in several cases | 3 | M | traced |  | fixed |
| 05-30 | Party pets have no frames | 3 | M | traced |  | fixed |
| 10-05 | Spell tooltips leave out the requirement and reagent lines | 3 | M | traced |  | fixed |
| 11-08 | Unit tooltips leave out PvP rank, owner, Resurrectable and Offline, and name the driven bot after your own character | 3 | M | traced | 10-10 10-11 | fixed |
| 12-10 | Text on unit frames, target of target and other stock interface options are absent | 3 | M | likely |  | fixed |
| 01-24 | The channel bar shows the spell name | 2 | S | traced |  | fixed |
| 01-26 | The honor page does not show your rank | 2 | S | traced |  | fixed |
| 01-28 | Item tooltip details differ from the original | 2 | S | traced |  | fixed |
| 02-05 | Item counts on the bar are wrong: non-consumables show a number, an empty consumable shows none and charges are ignored | 2 | S | traced | 03-37 | fixed |
| 02-06 | Pet bar and pet spellbook presses are not refused when the pet cannot act | 2 | S | traced |  | fixed |
| 02-11 | /cast cannot cast a pet's spell | 2 | S | traced |  | fixed |
| 02-12 | The out-of-range colour is computed for targets the spell cannot be used on, and never for items | 2 | S | traced |  | fixed |
| 05-33 | Nameplates do not flash red when their unit is hit | 2 | S | likely |  | fixed |
| 09-40 | Zone names are coloured as contested on normal (PvE) realms | 2 | S | traced |  | fixed, seen in game |
| 09-41 | An aura with a negative remaining time shows about 49 days | 2 | S | traced |  | fixed |
| 10-12 | Units that cannot be selected still show an overhead name | 2 | S | traced |  | fixed |
| 10-14 | Nameplate choices are forgotten and friendly totems get plates | 2 | S | traced |  | fixed |
| 10-17 | Emotes that need standing still are chosen from a hand-made list | 2 | S | traced |  | fixed |
| 10-20 | The leader crown is missing on the target frame | 2 | S | traced |  | fixed |
| 10-21 | Quest log titles always end in a member count | 2 | S | traced |  | fixed |
| 10-22 | Reputation headers unfold themselves on every reputation gain | 2 | S | traced |  | fixed |
| 10-28 | The indoor minimap picks its room by a different rule than the zone name | 2 | S | likely |  | fixed, seen in game |
| 11-22 | Paladins, shamans and druids see a ranged and ammo slot instead of a relic slot | 2 | S | traced |  | fixed |
| 11-16 | The world map cannot zoom out to the whole world | 2 | M | traced |  | fixed |
| 09-45 | An unknown unit's tooltip has a blank name line, and a refused name query is never asked again | 1 | S | traced |  | fixed |
| 10-07 | Gendered words in spell text are always the male form | 1 | S | traced |  | fixed |
| 10-26 | The spellbook tab does not flash when you learn a spell | 1 | S | traced |  | fixed |
| 11-15 | World unit tooltips vanish in half a second instead of two | 1 | S | traced |  | fixed |
| 11-18 | A minimap click with a ground spell armed pings instead of casting | 1 | S | likely |  | fixed |

## 6. Movement and camera

| Id | What is wrong today | Impact | Size | Read | Also reported as | Done |
|---|---|---:|---|---|---|---|
| 08-33 | The body can walk or fall through a building or object that is still loading | 4 | M | likely |  | partly |
| 06-02 | Other players are not moved on between packets, so they stutter, stop and snap | 4 | L | traced | 09-17 | fixed |
| 06-04 | Player collision is a set of rays from the centre line with one size for every race and form, not a body with volume | 4 | L | traced |  | partly, seen in game |
| 02-07 | Opening chat stops the character while W is held | 3 | S | traced |  | fixed |
| 05-16 | Fast riders can miss area triggers because no position is sent first | 3 | S | likely |  | fixed |
| 06-05 | Falls are reported wrongly to the server: walking off a ledge says 'launched upward', and no heartbeat is sent in the air | 3 | S | traced |  | fixed, seen in game |
| 06-12 | The wheel cannot zoom into first person | 3 | S | traced |  | fixed |
| 06-14 | Right-clicking the interface can turn the character | 3 | S | traced |  | fixed |
| 06-10 | Swim direction always follows the camera pitch, and there are no pitch keys | 3 | M | traced |  | fixed |
| 06-11 | Stock camera options are missing: water collision, smart pivot, follow terrain, head bob, saved views and the max distance setting | 3 | M | traced |  | fixed |
| 02-09 | Mouse wheel over any HUD element does not zoom the camera | 2 | S | likely |  | fixed |
| 06-06 | Mouse turning sends a facing packet every frame, and the walk toggle is never announced | 2 | S | traced |  | fixed |
| 06-09 | Holding Space jumps again on every landing | 2 | S | traced |  | fixed |
| 09-43 | Holding the right mouse button turns a seated character | 2 | S | traced |  | fixed |
| 06-07 | Walking into terrain that is not loaded is not stopped | 2 | M | traced |  | fixed |
| 06-08 | A lift carries its rider through walls instead of pushing the rider off | 2 | M | traced |  | fixed |
| 06-15 | Repair cursor is not cancelled by a right-click in the world or by a targeted spell | 1 | S | traced |  | fixed |
| 06-16 | Auto-follow is not ended by a knockback or a short teleport | 1 | S | traced |  | fixed |
| 09-18 | The time-skipped notice for other players is ignored | 1 | S | traced |  | not a problem |
| 09-20 | The start-swim and stop-swim notices for creatures are ignored | 1 | S | traced |  | fixed |

## 7. Characters and creatures

| Id | What is wrong today | Impact | Size | Read | Also reported as | Done |
|---|---|---:|---|---|---|---|
| 07-03 | Dragons do not play take-off and landing in combat | 4 | S | 2x |  | fixed |
| 08-01 | Modulate (Mod, Mod2x) batches on creatures and other players are drawn as plain alpha blends | 4 | S | 2x |  | fixed |
| 07-02 | A stun, sleep or similar aura does not hold its animation | 4 | M | traced |  | fixed |
| 07-05 | Idle fidgets never play | 4 | M | traced | 08-04 | fixed |
| 08-05 | Being hit interrupts another unit's swing, and frozen units still flinch | 4 | M | traced |  | fixed |
| 07-04 | Knockdown, lift-off and landing clips are cut by any movement change or new action | 3 | S | traced |  | fixed |
| 07-06 | Disarm is not shown | 3 | S | traced |  | fixed |
| 07-08 | The quest log shows no (Elite), (Dungeon), (Raid) or (PvP) tag | 3 | S | traced |  | fixed |
| 07-11 | Fighting and trading NPCs keep playing their work loop | 3 | S | traced |  | fixed |
| 07-16 | A seated bot you take over is not stood up when you move it | 3 | S | 2x |  | fixed |
| 08-11 | Bare feet, shirt cuffs and trouser parts show through boots, gloves and tabards in some outfits | 3 | S | traced |  | fixed |
| 01-17 | Swimming bodies never tilt up or down | 3 | M | traced |  | fixed |
| 01-18 | Melee hits draw no blood | 3 | M | likely |  | fixed |
| 05-07 | Guild tabards never show the guild's emblem | 3 | M | traced | 07-07 | fixed |
| 08-06 | Units and objects blink in and out of view instead of fading | 3 | M | traced |  | fixed |
| 08-08 | Bows do not bend and guns have no muzzle flash when they fire | 3 | M | traced |  | fixed |
| 07-14 | Recasting the same channel leaves other fishers and casters standing | 2 | S | traced |  | fixed |
| 07-15 | One-shot emotes use one simple upper-body rule | 2 | S | traced |  | fixed |
| 07-17 | The stable window shows no pet | 2 | S | traced |  | fixed |
| 08-07 | A fading helm, shoulder or mount goes patchy because its opaque texture's alpha is multiplied in | 2 | S | traced |  | fixed |
| 08-09 | Texture rotation and scale tracks on models are ignored | 2 | S | traced |  | fixed |
| 08-12 | Models that turn around a fixed vertical axis collapse when seen from straight above | 2 | S | traced |  | fixed |
| 01-30 | Reflected missiles do not fly back | 1 | S | traced |  | fixed |
| 03-38 | Goblin and other non-player-race NPCs get a human helmet model | 1 | S | traced |  | fixed |
| 07-18 | Loot sparkle and spell effects ignore the death moment | 1 | S | traced |  | fixed |
| 08-37 | One Orc female hair style cannot be chosen | 1 | S | likely |  | fixed |
| 12-22 | Slow-open PvP banners keep their old pose after a reset | 1 | S | unsure |  | fixed |

## 8. World, sky and light

| Id | What is wrong today | Impact | Size | Read | Also reported as | Done |
|---|---|---:|---|---|---|---|
| 08-18 | Being under water or dead does not change the world's light and fog | 4 | M | traced |  | fixed, seen in game |
| 08-20 | The night sky has no stars, and there is no sun or moon | 4 | M | traced |  | fixed |
| 08-02 | Environment-mapped (reflective) batches are drawn with the mesh's own UVs on creatures, players, doodads, game objects and spell models | 3 | M | traced |  | fixed |
| 08-03 | Translucent model batches are drawn in file order instead of the client's priority plane, distance and layer order | 3 | M | traced |  | partly |
| 08-21 | Buildings' own indoor fog is not used | 3 | M | traced |  | fixed, seen in game |
| 01-25 | The hover highlight is a fixed brightness | 2 | S | likely |  | fixed |
| 06-19 | There is no brightness setting for the finished picture | 2 | S | likely |  | fixed |
| 08-17 | Some light bands with out-of-order keys return the wrong colour | 2 | S | traced |  | fixed |
| 08-23 | A building's pools are drawn even when their room cannot be seen, with the type chosen per tile | 2 | S | traced |  | partly |
| 10-29 | Grass fades in a ring around the camera instead of along the view | 2 | S | traced |  | fixed |
| 07-13 | The sea fades to its deep colour too fast near the shore | 2 | M | likely |  | fixed |
| 08-14 | Doodads and building exteriors are lit per pixel with a different clamp | 2 | M | traced |  | fixed |
| 08-19 | The underwater screen wave and drifting motes are missing | 2 | M | traced |  | fixed, seen in game |
| 08-22 | Portal culling lets whole outer shells through and loses always-draw groups | 2 | M | likely |  | fixed |
| 08-34 | Ships and zeppelins: props and engine sound do not follow the ship, and it vanishes at the map border | 2 | M | likely |  | fixed, seen in game |

## 9. Sound

| Id | What is wrong today | Impact | Size | Read | Also reported as | Done |
|---|---|---:|---|---|---|---|
| 08-24 | Street lamps, campfires, waterfalls and windmills make no sound | 4 | M | traced |  | fixed |
| 10-01 | The character never speaks its refusals (error speech) | 4 | M | 2x | 12-06 | fixed |
| 08-25 | Large bodies fall without a thud or a shake | 3 | S | traced |  | fixed |
| 08-26 | Doors and chests play their open and close sound twice | 3 | S | traced |  | fixed |
| 08-27 | Ghosts hear the normal zone sounds | 3 | S | traced |  | fixed |
| 09-25 | Every landed hit plays the pain grunt | 3 | S | traced |  | fixed |
| 10-15 | Zones with missing music tracks fall silent for minutes, or until you leave | 3 | S | 2x |  | fixed |
| 10-16 | Emote voices play for everyone in earshot | 3 | S | traced |  | fixed |
| 07-12 | A crushing blow plays a hurt sound that 1.12 leaves silent | 1 | S | traced |  | fixed |
| 09-42 | Jumping on a falling lift can play the hard-landing grunt | 1 | S | traced |  | fixed |

## 10. Quests and NPCs

| Id | What is wrong today | Impact | Size | Read | Also reported as | Done |
|---|---|---:|---|---|---|---|
| 04-01 | Quest accept and turn-in print nothing in chat | 4 | S | 2x |  | fixed, seen in game |
| 04-09 | Right-click on a vendor with an item on the cursor does not sell it, and re-clicking the open NPC asks again | 3 | S | traced |  | fixed |
| 04-11 | Companion pets and guardians are named by a query the server never answers | 3 | S | traced |  | fixed |
| 04-12 | Your share of group money prints no line | 3 | S | traced |  | fixed |
| 04-13 | A battleground ghost is not picked up by the spirit guide | 3 | S | traced |  | partly |
| 04-10 | Flight routes and fares use straight lines instead of flight-path length | 3 | M | traced |  | fixed |
| 01-23 | A unit's halo can take a click from an object under the pointer | 2 | S | traced |  | fixed |
| 04-04 | Quests inside a zone header are in log-slot order, not level then title | 2 | S | traced |  | fixed |
| 04-05 | The abandon question does not name the quest items that will be destroyed | 2 | S | traced |  | not a problem |
| 04-06 | Quest item progress toasts come from bag counts | 2 | S | likely |  | fixed |
| 04-07 | The selected quest puts no gold guide arrow on the minimap | 2 | S | traced |  | fixed |
| 04-16 | A game-object objective without its own text reads 'Objective' | 2 | S | traced |  | fixed |
| 04-17 | The trade window stays open when you walk away | 2 | S | likely |  | fixed |
| 11-09 | The quest log has no line for a required reputation | 2 | S | traced |  | fixed |
| 04-08 | Quest giver marks ignore hostility and do not refresh at once on revive | 1 | S | likely |  | fixed |
| 04-14 | Books and plaques ignore their language | 1 | S | traced |  | fixed |
| 04-15 | Timed quests are judged only by the server's failed bit | 1 | S | likely |  | fixed |
| 09-44 | An open NPC window stays open when the player shapeshifts | 1 | S | traced |  | fixed |

## 11. Login, loading and robustness

| Id | What is wrong today | Impact | Size | Read | Also reported as | Done |
|---|---|---:|---|---|---|---|
| 09-07 | A refused instance entrance does not say why | 3 | S | traced |  | fixed |
| 09-08 | Character select does not notice that the server has gone away | 3 | S | traced |  | fixed |
| 09-12 | Login failures show technical text, and one success code is treated as a failure | 3 | S | traced |  | fixed |
| 09-33 | The loading screen has no way out when the arrival spot never becomes ready at login | 3 | S | traced |  | fixed |
| 09-09 | A login queue is treated as a refused login | 3 | M | traced |  | fixed |
| 08-36 | Some modified textures, building groups and archives fail to load or hide a missing file | 2 | S | traced |  | fixed |
| 09-10 | A server that sends a Warden request cannot be logged in to | 2 | S | traced | 00-01 | fixed |
| 09-13 | One damaged object-update packet can ask for gigabytes of memory, and one bad block loses the whole packet | 2 | S | traced |  | fixed |
| 09-31 | The loading screen shows no tip of the day | 2 | S | traced | 10-24 12-18 | fixed |
| 09-38 | A crash leaves no report file | 2 | S | traced |  | fixed |
| 09-11 | Accounts protected by a PIN cannot log in | 2 | M | traced | 12-21 | fixed |
| 09-32 | A teleport within the same map can put up the full loading screen | 2 | M | traced |  | skipped |
| 09-36 | The realm list lacks realm categories, population words and a remembered realm, and names some realm types wrongly | 2 | M | traced |  | fixed |
| 09-37 | Cancel or Escape on the realm list logs you out even when you came from character select | 2 | M | traced |  | fixed |
| 09-47 | Only one object-update packet is applied per frame | 2 | M | likely |  | fixed |
| 08-16 | A model that fails to load is drawn as nothing | 1 | S | likely |  | fixed |
| 09-15 | A unit created mid-path with two final-facing flags is read in the wrong order | 1 | S | likely |  | fixed |
| 09-16 | An out-of-range block can remove the player's own body | 1 | S | traced |  | fixed |
| 09-34 | Server changes to the game clock are ignored after login | 1 | S | traced |  | fixed |
| 09-35 | The game-object reset packet is ignored | 1 | S | traced |  | fixed |
| 00-02 | A client in another language shows empty names | 1 | M | likely |  | fixed |
| 08-35 | Terrain tiles from modified data are read by position rather than through their index | 1 | M | traced |  | partly |

## 12. Whole features we do not have

| Id | What is wrong today | Impact | Size | Read | Also reported as | Done |
|---|---|---:|---|---|---|---|
| 05-04 | There is no raid window: raid members, subgroups and assistants cannot be seen or managed | 4 | L | traced | 12-03 | fixed, seen in game |
| 04-03 | Meeting stones do nothing | 3 | M | traced | 05-28 08-28 09-29 12-15 | fixed |
| 05-06 | Guild charters do not exist: no guild can be founded from the client | 3 | L | traced | 09-28 12-04 | fixed, seen in game |
| 09-30 | Race intro and other cinematics are skipped, and the startup movies do not exist | 3 | L | traced | 12-13 | fixed |
| 06-13 | Click-to-Move does not exist | 2 | M | traced | 12-12 | fixed, seen in game |
| 12-20 | The login screen's Cinematics, Credits and Terms of Use buttons do nothing | 1 | S | traced |  | fixed |
| 11-17 | The opening movie and the Cinematics button do nothing | 1 | L | traced |  | fixed |

## 13. Needs Nico's decision first

| Id | What is wrong today | Impact | Size | Read | Also reported as | Done |
|---|---|---:|---|---|---|---|
| 08-13 | Units in sunlight are lit at 1.0 instead of 2.5, and terrain shadow does not darken them | 4 | M | traced |  | fixed, seen in game |
| 08-15 | The camera's field of view is a fixed 70 degrees | 3 | S | traced |  | fixed |
| 01-27 | Overhead names and rings ignore PvP state and player ownership | 2 | S | traced |  | fixed |
| 05-17 | Being idle never sits you down, marks you away or logs you out | 2 | S | traced | 12-16 | fixed |
| 11-20 | Self-cast is always automatic and cannot be turned off or put on a key | 2 | S | traced |  | fixed |
| 09-14 | A malformed account-data packet disconnects the player, and data stored on the server is never used | 2 | M | traced | 12-19 | fixed |
| 04-02 | The tutorial system is absent | 2 | L | traced | 12-17 | |
| 08-38 | Sound always keeps playing when the game is in the background | 1 | S | traced |  | fixed |
