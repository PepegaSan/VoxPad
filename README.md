# VoxPad

**Offline voice commands for Windows games and apps.** Say “four” to tap **4**. Say “forward” to hold **W**, add “right” for **W + D**, then say “stop” to release both keys. You can change the words, keys and hold times.

> **World of Warcraft — use at your own risk**
>
> VoxPad is an independent accessibility tool. The Windows app turns speech into simulated keystrokes, and the optional WoW add-on manages bindings in the game. Blizzard has not approved VoxPad. [Blizzard Customer Support](https://us.forums.blizzard.com/en/wow/t/okay-accessibility-programs-to-use-for-wow/2114504) has explained that it cannot approve third-party programs. Silence from Blizzard does not imply permission.
>
> Even when you use VoxPad for accessibility, we cannot guarantee that Blizzard will allow your setup. If Blizzard considers your use a violation, your account could be suspended or closed. Before using Game mode, review [Blizzard’s license agreement](https://www.blizzard.com/en-gb/legal/2c72a35c-bf1b-4ae6-99ec-80624e1b429c/blizzard-end-user-license-agreement) and the [WoW add-on policy](https://eu.forums.blizzard.com/en/wow/t/wow-user-interface-add-on-development-policy/1642).

[**Download VoxPad.exe for Windows x64**](https://github.com/PepegaSan/VoxPad/releases/latest/download/VoxPad.exe) · [SHA-256 checksum](https://github.com/PepegaSan/VoxPad/releases/latest/download/VoxPad.exe.sha256) · [Release notes](https://github.com/PepegaSan/VoxPad/releases/latest)

**VoxPad 1.13.0** can [move your profiles, training and WoW Forever add-on settings to another PC](#back-up-and-restore) in one ZIP. The EXE includes add-on **1.12.0**. [WoW quick start](#wow-quick-start) covers all nine classes. You can also use VoxPad without WoW.

| Download | What to do |
| --- | --- |
| [Windows bundle with English and German guides](https://github.com/PepegaSan/VoxPad/releases/download/v1.13.0/VoxPad-1.13.0-Windows-x64.zip) | Extract the ZIP and open **Start-EN.html**. Für die deutsche Anleitung öffne **Start-DE.html**. The bundle includes the EXE, speech models and add-on. |
| [WoW Forever add-on only](https://github.com/PepegaSan/VoxPad/releases/download/v1.13.0/VoxPad-WoW-Forever-1.12.0.zip) | For a first manual installation, extract the **VoxPad** folder into `_forever_/Interface/AddOns/`. To restore a full backup, just use the EXE. |

**Already using the add-on?** Use **Update add-on** in VoxPad to keep your bindings. The manual download contains an empty `Bindings.lua`. Overwriting your existing file would clear the transferred profiles in WoW. If you already have add-on 1.12.0, you can leave it installed.

![VoxPad in English test mode with the input selector, recognition threshold, and the twelve default voice commands](docs/voxpad.png)

## Install and try it

1. Download [VoxPad.exe](https://github.com/PepegaSan/VoxPad/releases/latest/download/VoxPad.exe) on a 64-bit Windows 10 or 11 PC with .NET Framework 4.7.2 or newer. The standalone app includes both speech models. It needs no installer, Python, account or API key.
2. Save the EXE in a folder you want to keep and open it. This release is unsigned. The microphone is off and **Test mode** is selected at launch.
3. Choose **English** or **Deutsch** in the top-right menu. The menu controls both the interface and the spoken commands. Each language keeps its own command list and settings. Stop the microphone before switching.
4. Choose your microphone at the top. A virtual input such as NVIDIA Broadcast works as an input device. Start with **Vosk**, which runs locally and can work offline.
5. Click **Start microphone**. The first start unpacks the selected speech model. Say **“four”** once and pause briefly. Look for **MATCH 1** and **4**. Test mode displays the result without sending any keys.

To check the download, run `Get-FileHash .\VoxPad.exe -Algorithm SHA256` in PowerShell from the download folder. Compare the result with [VoxPad.exe.sha256](https://github.com/PepegaSan/VoxPad/releases/latest/download/VoxPad.exe.sha256). The source archives on the release page contain the build script and tests.

## Use it in a game

Open your game first. Stop the microphone, select **Game mode**, pick the game window, start the microphone and switch to the game. Use the refresh button if the window is missing. VoxPad checks the foreground window before sending each press and releases held keys when you switch away.

**Say “stop” to release all keys and keep listening.** To switch the microphone off during a game, press **F8** or click **Stop microphone**. If F8 is already assigned, check the shortcut below the button. The phrase “microphone off” works only in test mode.

In-game chat is part of the same window. Stop the microphone before typing. Speech recognition can make mistakes and has a short delay. Test your commands before relying on them. Some games restrict or ignore simulated input. Check your game's rules before using VoxPad.

## Game profiles

1. Stop listening. Next to **Profile**, choose **+ New profile** and give it a name.
2. Select a running game window or type its executable filename, such as `ExampleGame.exe`. Select the game itself if it also has a launcher.
3. Keep the copy option checked to start with your current commands, or clear it for a blank list. **Save** opens the new profile. Changes to the copy are independent of the original.
4. Choose **New command**. For example, if you use **Shift + 4** for a healing ability, enter “heal”, choose **4** and **Tap**, then check **Shift**. Pick the binding you actually use. VoxPad does not read the game's action bar.
5. Try it in **Test mode**. In **Game mode**, choose the game window and check the profile name. Start the microphone and switch to that exact window.

**To switch characters manually**, create a profile called “Druid”, then choose **+ New profile** again. Keep the same EXE, name the new profile “Mage” and add your own spells. To switch, stop the microphone, select the character in **Profile** and start listening again. The selected game window stays in place. VoxPad remembers your last choice for each game and language when you next select its window. For automatic switching inside WoW Forever, follow the instructions below.

<details>
<summary>Preview the profile editor</summary>

![Creating an Adventure profile for ExampleGame.exe](docs/game-profile.png)

</details>

The app starts in **Default**. Games without a linked profile use Default. Each profile needs a distinct name within its game. Two installations with the same EXE name share the same list of profiles. Only the specific foreground window you selected can receive a press. Switching away releases held keys.

Use the pencil button to rename, relink or delete a game profile. Profiles share voice training within the same language and prefix setting. A trained word is active only if it is in the current command list. The same phrase can trigger different keys for each character.

## Quiet speech

If you need to raise your voice, stop listening, choose Vosk and your profile, then turn on Quiet speech below the recognition threshold. Speak at your normal volume in Test mode and check for false matches during conversation or background noise. Turn it off again if needed. This setting applies to the selected profile and its voice training. The threshold controls the confidence required to accept a command. It does not adjust volume. If a filter cuts off the start of words, compare the direct microphone input in Test mode.

## WoW Forever templates and hotkeys

### WoW quick start

1. Stop listening and open **WoW quick start** from the main screen. Choose your class from the nine buttons. Only the selected class is sent as a new profile. Click anywhere on a spell row to select it or use **Select all** for the entire class. The search keeps your selections. Use the **Voice command** column to see what to say. Some names have shorter spoken alternatives for the offline model.
2. Leave shared controls checked to keep movement and other commands common to your WoW profiles. Choose **Review transfer**. On a new installation, select **Install add-on** and locate `_forever_/Wow.exe`. Use **Update add-on** for an earlier installation. With two or more profiles, you can also turn on **Auto-switch by character**.
3. Check the reserved voice shortcuts for conflicts, then click **Create and send**. This creates a separate profile. You can go back or cancel before sending. **Voice only** means you do not have to assign individual keys in VoxPad or WoW. The add-on temporarily reserves the listed combinations while enabled. Your normal action bar slots stay in place.
4. Restart WoW after the first installation or type `/reload` after changes. Outside combat, open `/voxpad`, use the arrows to select the new quick start profile and click **Enable profile**. Only learned spells in the correct form can be cast. Test your phrases in VoxPad before starting Game mode.

### Assign your own keys

1. Stop listening and choose the correct game profile. Open **WoW templates** and choose a class from the dropdown. This changes the list you browse. The **Profile** selector determines where changes are saved.
2. Browse by category or search by German or English spell name. Filter for unassigned spells to see which ones still need a key. Each rank shares a single entry. Existing commands with matching names appear with their current keys.
3. Pick a spell such as **Fire Blast**. Choose a key and optional modifiers, then save. You can shorten the spoken phrase while keeping the spell name in the overview. Unassigned spells are excluded from listening and training. Deleting a binding makes the template available again.
4. Open **Hotkey overview** to see all commands in the selected profile, including movement, shortcuts and hold actions. Shared keys appear in orange. Choose **Copy table** to paste the visible rows into a spreadsheet. You can view the list while listening. Stop the microphone to edit it.
5. To bind spells directly, use **Send to WoW** as described below. You can also put spells on your action bars and assign the keys manually.

![Druid template filtered to Restoration spells with no assigned keys](docs/wow-templates.png)

Vosk checks the local vocabulary in the spell editor. For unfamiliar names, use a short phrase or train the full name with the prefix off. If some commands are unavailable at startup, you can choose to listen for the remaining ones. Test each new command before turning on Game mode.

### Class lists for WoW Forever 1.60.1

Each of the nine classes has a separate template. The 487 entries include active class abilities, talent spells and selected utility commands. Availability depends on your level, talents, faction and quests. Some class skills also require a stance, a target, reagents or a pet. VoxPad sends one input for the selected spell. WoW checks whether it can be used. The lists exclude passive effects, individual ranks, crafting recipes and commands found only in a pet's spellbook.

| Class and spellbook | German names | Entries | Active talents |
| --- | --- | ---: | --- |
| [Druid](https://wowforevertalents.com/abilities/druid/) | [Druide](https://azeroth.wiki/de/forever/zauberbuch/druide) | 58 | [Talents](https://wowforevertalents.com/druid/) |
| [Hunter](https://wowforevertalents.com/abilities/hunter/) | [Jäger](https://azeroth.wiki/de/forever/zauberbuch/jager) | 64 | [Talents](https://wowforevertalents.com/hunter/) |
| [Mage](https://wowforevertalents.com/abilities/mage/) | [Magier](https://azeroth.wiki/de/forever/zauberbuch/magier) | 63 | [Talents](https://wowforevertalents.com/mage/) |
| [Paladin](https://wowforevertalents.com/abilities/paladin/) | [Paladin](https://azeroth.wiki/de/forever/zauberbuch/paladin) | 50 | [Talents](https://wowforevertalents.com/paladin/) |
| [Priest](https://wowforevertalents.com/abilities/priest/) | [Priester](https://azeroth.wiki/de/forever/zauberbuch/priester) | 56 | [Talents](https://wowforevertalents.com/priest/) |
| [Rogue](https://wowforevertalents.com/abilities/rogue/) | [Schurke](https://azeroth.wiki/de/forever/zauberbuch/schurke) | 40 | [Talents](https://wowforevertalents.com/rogue/) |
| [Shaman](https://wowforevertalents.com/abilities/shaman/) | [Schamane](https://azeroth.wiki/de/forever/zauberbuch/schamane) | 54 | [Talents](https://wowforevertalents.com/shaman/) |
| [Warlock](https://wowforevertalents.com/abilities/warlock/) | [Hexenmeister](https://azeroth.wiki/de/forever/zauberbuch/hexenmeister) | 56 | [Talents](https://wowforevertalents.com/warlock/) |
| [Warrior](https://wowforevertalents.com/abilities/warrior/) | [Krieger](https://azeroth.wiki/de/forever/zauberbuch/krieger) | 46 | [Talents](https://wowforevertalents.com/warrior/) |

For **Auto-switch by character**, select the spells you use regularly. VoxPad needs a distinct voice shortcut for each distinct command in the combined profiles. If there are too many, sending is blocked to prevent collisions. Choose fewer spells or clear **Auto-switch by character**, send the profiles and manually select the same profile in both VoxPad and the add-on. All nine complete lists can be stored this way. When two classes share a spell name, the spell editor shows its class.

### Transfer profiles to WoW Forever

1. Stop listening. Open your **Wow.exe** profile, then **Hotkey overview → Send to WoW**. Use **Install add-on** and select the game's Wow.exe in the _forever_ folder. Confirm the destination. The EXE includes the readable Lua source and an empty binding file. **Update add-on** keeps existing assignments and rejects modified source files.
2. **Manual mode** sends one profile. Select the same one in VoxPad and in WoW. **Auto-switch by character** sends all WoW spell profiles in the current language together. Each needs at least one linked spell. Check every shortcut and any skipped commands in the preview. Click **Send profiles**.
3. Restart WoW once after installation. After editing a profile, send it again and type /reload in game. Review the keys and approve once per character outside combat. Use /voxpad to see the preview, /voxpad next to cycle profiles, /voxpad on to confirm the visible preview and /voxpad off to restore the previous bindings.
4. Choose the active WoW window in Game mode. Auto mode uses the selected profile's microphone, threshold, prefix and speech engine. It listens for the combined vocabulary. WoW selects the approved character profile. Only the add-on knows which profile is active. The app does not read live game state or capture the screen. The desktop selection is still used for editing, training and Test mode. To return to manual mode, clear the checkbox and send the profiles again.

In auto mode the add-on reserves the extra voice shortcuts for the entire group and blocks the ones that belong to other profiles. The same phrase can select different spells on different characters. Aliases for the same action must agree. Non-spell commands such as movement pass through directly when their phrase, key and duration match across all profiles. Character-specific number taps can invoke normal WoW action bar slots only. Other unmatched general commands are listed as inactive. Stop listening when logging out, at character selection, before typing into chat, or while the add-on is inactive. Restart listening only after checking the active profile. Keep the extra shortcuts free of conflicting software or bindings.

In German WoW profiles, the Druid spell **Starfire** can reuse training for both “Sternenfeuer” and “Sternfeuer”. Explicitly distinct commands stay separate. If the automatic voice shortcuts change after upgrading, send the profiles again, type `/reload` and review them in WoW.

The exported `Bindings.lua` includes profile IDs, display names, spell names, keys and form restrictions. Treat it as personal. Share only clean packages.

The add-on uses the character's spellbook and WoW's [temporary binding API](https://warcraft.wiki.gg/wiki/API%3ASetOverrideBinding). It does not write to BindPad, move action bar slots or permanently change WoW's keyboard settings. An active override also affects manual keyboard use. Unlearned spells and disallowed forms consume their assigned key without casting an unrelated action. Check the preview for conflicts with movement, menus and other add-ons. Other add-ons that override the same shortcut can interfere.

When multiple spells share a key, assign non-overlapping forms. For example, assign Wrath, Claw and Maul to 1 in caster, cat and bear forms. WoW uses a [secure attribute driver](https://warcraft.wiki.gg/wiki/SecureStateDriver) to select the spell for a physical press. Each spoken command sends **one** separate shortcut shown under **Voice key** so only that spell can be triggered. Reserve those shortcuts for VoxPad. If you have not enabled the correct add-on profile, WoW may interpret these keys as normal keyboard input. VoxPad cannot read the active character or verify in-game approval. Check the active profile in WoW before starting Game mode. Test mode displays the assigned physical key.

Use tap actions for linked spells. Windows-key combinations, Esc, Tab and Enter are excluded from spell transfer. Voice training and movement stay in VoxPad. In manual mode a number command still presses the corresponding physical key. You can link a command to a spell in the editor. The add-on receives no live speech or game data from another process.

### Show the last spell and its cooldown

With an approved profile active, type **/voxpad last** or turn on **Last spell** in **/voxpad**. The optional icon starts off. It shows the last successful spell from your character's spellbook, whether cast by voice or by hand. A new successful cast replaces the previous icon. Failed casts, other players' spells and identities WoW keeps private are ignored.

The game renders its own cooldown or recharge timer. There is no countdown for the global cooldown alone. When the number disappears, other restrictions such as mana, range or form may still apply. The indicator never casts, suggests a next spell, or changes your action bars.

Drag outside combat and hover to see the spell tooltip and assigned key. **/voxpad size** cycles through four sizes. **/voxpad reset** restores the starting size and position. **/voxpad hide** hides only the icon. The settings are saved per character. Stop the microphone before typing chat commands.

If you also want a physical hotkey, choose it once in the VoxPad editor and transfer the changes. No second assignment in the WoW menu is needed. The transfer preview shows the separate shortcuts used by auto mode to distinguish characters and forms.

## Keyboard shortcuts

Choose a single key and add any combination of **Shift**, **Ctrl**, **Alt** and **Windows**. The editor previews the resulting shortcut before you save. In German, Ctrl is labeled **Strg**. For the German command “Verjüngung”, select **4**, **Tippen** and **Shift** to send **Shift + 4**.

Select **Windows** to include the left Windows key, shown as **Win** in the preview. Windows may handle these shortcuts even while your game is active. Check your binding in **Test mode** first. No keys are sent in that mode.

![Setting up the voice command heal to tap Shift and 4 together](docs/keyboard-shortcut.png)

**Tap**, **Hold** and timed presses apply to the entire shortcut. The main key releases first. Two bindings using the same modifiers can share them, so you can hold **Shift + W** and tap **Shift + 4**. Release a held shortcut before using a conflicting modifier or a plain key. Holding a modifier can also affect your own keyboard input.

VoxPad skips new presses while you are holding Shift, Ctrl, Alt or a Windows key on the keyboard. F8 stays reserved for stopping. Common system shortcuts such as Alt + F4, Alt + Tab and Ctrl + Esc are unavailable. Test mode displays the entire combination without pressing it.

## Default commands

| English | Deutsch | Action |
| --- | --- | --- |
| one, two, three, four, five | eins, zwei, drei, vier, fünf | Tap the corresponding number key |
| T, pronounced “tea” | T, pronounced “Tee” | Tap T |
| forward / back | vorwärts / zurück | Hold W / S |
| left / right | links / rechts | Hold A / D |
| map | Karte | Tap M |
| jump | Springen | Tap Space |
| stop | Stopp | Release all held keys |
| microphone off | Mikrofon aus | Stop listening in test mode only. Ignored in game mode. |

You can combine perpendicular directions. If W and D are held, say “right” again to release D and keep W down. Opposite directions replace each other.

VoxPad can process up to six identical commands spoken together. “Four four” taps 4 twice. If D is free, “right right” presses and releases it. A focus change cancels pending repeats. A short pause between commands helps the recognizer separate them.

With the prefix off, try **“number four”**, **“number five”** or **“move right”**. German examples include **“Nummer vier”**, **“Nummer fünf”**, **“Nummer sechs”** and **“nach rechts”**. These alternatives only work for commands already in your list. Custom phrases take priority.

Vosk can recognize a German compound such as **“Frostblitz”** even when the dictionary contains only its individual parts. Say it normally. Both parts must be heard together for the combined spelling. An explicit two-word command takes priority. To use both “vier” and “Frostblitz” for 4, add both phrases to the same profile.

## Customize your controls

Stop the microphone to edit a row or choose **New command**. Spell out numbers. You can map several phrases to the same key.

- **Tap** sends a short press.
- **Hold** keeps the key down until you repeat the command, say “stop” or leave the target window.
- **Timed** actions last from 0.5 to 30 seconds. For example, assign “short walk” to W for 3 seconds.

Enable **Require “key” before commands** to say “key four” instead of “four”. In German the prefix is “Taste”. Say “stop” without the prefix. In test mode, “microphone off” also works without the prefix.

## Train your own pronunciation

<details>
<summary>Preview the voice training window</summary>

![Voice training with the default command list and a choice of individual or all commands](docs/voice-training.png)

</details>

1. Stop listening, select **Vosk** and choose the microphone you normally use. Keep the same input and audio filters when you play.
2. Click **Voice training**. Choose any commands from your list, including your own phrases. **None** clears the selection. **All** selects the entire list. If two words sound alike, training both helps VoxPad compare them.
3. Select **Start training**. Say the displayed command three times at your usual volume, waiting for the prompt to change each time. **Retry this command** restarts the current word. Training sends no keystrokes.
4. The microphone turns off after the last sample. **Save** adds three examples for each selected command and finishes training. **Save and repeat** saves the round and turns the microphone back on for the same commands. You can also train the same command again later. The sample count next to each phrase increases from 3 to 6, 9 and so on.
5. Try a slightly different speaking pace in another round. Verify the results in **Test mode**. Cancel, F8, leaving the window during capture or one minute without an accepted sample discards only the unsaved round.
6. To clear all rounds for a command, select it in **Voice training**, click **Delete patterns** and confirm. This clears that word's examples across profiles using the same language and prefix setting. Other commands and key bindings stay in place.

Patterns help Vosk compare short sounds. The message under the level meter tells you when a pattern has helped. Similar words or a missing initial sound can still lead to a missed or mistaken command. The confidence threshold still applies. The Windows engine does not use this training. Languages and prefix modes have separate patterns. With the prefix enabled, say the whole phrase including “key” or “Taste”.

For German single words starting with F or V, Vosk can use a second comparison when the beginning sounds different. It checks two examples from the same training round and keeps the end of the word intact. Existing saved patterns work without retraining. A completely missing sound can still be hard to distinguish from similar words.

VoxPad compares each round separately and looks for two close matches within the same round. Training a second phrase on the same key keeps the two phrases separate. More examples can help with variations in pronunciation. Accuracy can still vary, especially with background noise.

## Back up and restore

Stop listening and open **Backup** next to **Profile**. To move to another PC, use VoxPad **1.13.0 or later** on both machines. One ZIP carries both languages, your default commands, game profiles, shortcuts, last profile choices, microphone and recognition settings, update preference and all saved training rounds.

### Save everything

1. If you play WoW Forever 1.60, log out or close the game first. WoW writes character settings to disk on logout or `/reload`. A backup made during play can only include the last saved state.
2. Check the WoW folder shown in VoxPad. If yours is missing or incorrect, select **Choose Wow.exe** and locate `_forever_\Wow.exe`. Skip this step if you only use the desktop app.
3. Choose **Save everything** and save the ZIP. VoxPad verifies it and shows the counts. Look for **WoW Forever**, the number of bindings and the number of saved characters before retiring your old PC.

The WoW data comes from the last transfer to `Bindings.lua` and each character's saved VoxPad settings. This includes the selected profile, enabled or disabled state, approvals and the last-spell icon's visibility, size and position. Edits you haven't sent to WoW stay in your desktop profiles. Send them before backing up if you want the game to use them too.

### Restore on another PC

1. Install WoW Forever if needed and **close the game**. In VoxPad choose **Backup → Load backup** and select your ZIP. Review the counts and the destination folder. You can still cancel.
2. Leave **Set up the WoW add-on and restore character settings** checked. If prompted, select the new installation's `_forever_\Wow.exe`. Clear the checkbox for a desktop-only restore.
3. Choose **Replace now**. VoxPad saves the current data under `%LOCALAPPDATA%\SprachTaste\Backups` first. It replaces the desktop data for **both** languages, removing profiles and training absent from the ZIP. With WoW selected, VoxPad installs or updates the bundled add-on as needed, replaces the transferred bindings and restores settings for the saved account folders, realms and characters. It leaves other characters' files, other add-ons and WoW's own action bars alone.
4. Check your microphone and profile in **Test mode**. Start WoW and make sure the add-on is enabled. Matching characters keep approvals for unchanged bindings. **Reconfirm** counts saved selections that no longer match their approval. Changes to shared voice shortcuts can also cause this. If prompted, review and approve with `/voxpad` outside combat. A different account folder, realm or character needs its own approval.

**Older backups** still restore the desktop app and leave WoW untouched. If your ZIP lacks WoW data and you are moving PCs, use **Install add-on**, send your profiles, restart WoW and confirm per character. For an ordinary app update you can keep your installed add-on 1.12.0 and your `Bindings.lua`.

**Keep the ZIP private.** It is unencrypted and may contain voice features, game profiles, WoW account folder names, realms and character names. Only load your own backups. Checksums detect corruption but cannot prove who made a ZIP. VoxPad stores validated add-on data in `WoW/VoxPad.xml` and rebuilds the Lua files using the EXE. The backup excludes recordings, program files, speech models and other backups. Deleting a voice pattern leaves copies in earlier backups.

<details>
<summary>Preview the backup panel</summary>

![Backup options to save everything to a ZIP file or load an existing backup](docs/backup.png)

</details>

## Microphone interruptions

Test and game modes have no inactivity timer. A quiet audio stream keeps listening active. Losing focus releases the keys and waits for the selected window. Closing the selected game window stops listening.

If the input stops delivering audio buffers for 2.5 seconds or the audio connection breaks, VoxPad releases all keys and cancels pending repeats. It retries after delays of one, two and three seconds. Test mode stops after three failed attempts. Game mode keeps checking every 15 seconds while the selected game window exists. VoxPad reconnects only when exactly one input matches the original name. Once audio data arrives, say a fresh command.

Use **Stop microphone** or **F8** to cancel recovery. A deliberate stop, a speech engine error or closing the game ends the session. Voice training has its own one-minute timeout without an accepted example.

Open **History** below the microphone button to see recent starts, stops, interruptions and recoveries. VoxPad keeps the last 32 timestamps and event types in `mic-history.txt` in the local data folder. It excludes this history from backups. Use **Clear history** to erase the entries.

## Troubleshooting

| Symptom | What to check |
| --- | --- |
| The meter stays flat when you speak | Check the selected input and Windows microphone access for desktop apps. Refresh the input list. If you use a virtual microphone, try the physical one for comparison. |
| Listening stopped in a game | Read the reason under the meter before restarting. For an input interruption, check the selected device and any virtual audio software, refresh the list and start listening again. |
| The meter moves but the key does not appear | Check the language and prefix switch. Say one command, then pause. Try a longer phrase. The message under the meter describes the latest sound, while the match panel retains the last recognized command. |
| The app reports a match below the threshold | Reduce the threshold slightly and retest. Lowering it cannot recover a word the recognizer never matched. |
| Unexpected commands trigger | Try a more distinct phrase, enable the prefix or raise the threshold. A high score is not a guarantee of accuracy. |
| Vosk reports an unknown word | Train that command with the prefix off, use a different word or select the **Windows** engine. The latter requires the corresponding Windows desktop speech recognizer for US English or German (Germany). |
| Keys show up in test mode but not in the game | Select the correct game window, start game mode and focus that window. The application may not accept simulated input. |

## Updates

**Upgrading from 1.4 or earlier** — Close VoxPad and replace your EXE once with the [latest download](https://github.com/PepegaSan/VoxPad/releases/latest/download/VoxPad.exe). Version 1.5.0 introduced the built-in updater.

**Upgrading from 1.5 or later** — Stop listening and open **Updates**. The app keeps your profiles, key bindings and voice training. If you use WoW, install or update the add-on separately in the transfer preview. From 1.7 onward, you can use **Backup → Save everything** before updating.

At startup, VoxPad checks the [latest stable GitHub release](https://github.com/PepegaSan/VoxPad/releases/latest) in the background. A newer version appears at the top of the window. To check manually or switch off startup checks, stop the microphone and open **Updates**. Speech recognition still works without an internet connection.

Choose **Install update** to download and install the new version. Keep VoxPad in a folder you can write to. The updater checks the version, size and SHA-256 hash against GitHub's release metadata and the checksum file. These checks rely on the same GitHub repository. The EXE is unsigned. VoxPad restarts in test mode with the microphone off.

The installer replaces only the program file. If it cannot launch the new EXE, it attempts to restore the previous one. If an update fails, you can still download the EXE manually.

## Privacy and local data

VoxPad processes speech locally. It keeps temporary audio buffers in memory and does not save recordings or send speech to a server. Selecting a microphone does not change Windows settings.

When you save training, VoxPad stores numerical voice features and the corresponding phrases locally in files named `Patterns.*.dat` under `%LOCALAPPDATA%\SprachTaste`. Treat them as personal data. To clear all training, close the app and remove just those pattern files.

Update checks contact GitHub without a personal access token. They do not send your bindings, game names, voice patterns or audio.

Desktop preferences and profiles stay in `%LOCALAPPDATA%\SprachTaste`. German default commands use `Befehle.xml`, English default commands use `Commands.en.xml`, and `language.txt` stores the language selection. Game profiles live under `Profiles\de` and `Profiles\en`. Each language's `selected.txt` remembers the last profile IDs for games with multiple profiles. The update preference is stored in `update-check.txt`. The Vosk subfolder holds the runtime, extracted models and third-party notices.

For WoW Forever, VoxPad remembers the local add-on folder in `wow-addon.txt`. The transferred bindings live in `_forever_\Interface\AddOns\VoxPad\Bindings.lua`. WoW saves VoxPad's character settings in `_forever_\WTF\Account\<account>\<realm>\<character>\SavedVariables\VoxPad.lua`. See [Back up and restore](#back-up-and-restore) before moving PCs.

If you tested VoxPad 1.3, saving another round upgrades the file to the multiple-round format used from 1.4 onward. Keep a copy of your 1.3 pattern files before saving if you plan to return to 1.3.

## Build from source

Use PowerShell on Windows x64 with .NET Framework 4.7.2 or newer. From the repository root, run

```powershell
.\build.ps1
```

The build downloads the two pinned models and the Vosk Windows package from their upstream publishers, verifies SHA-256 hashes, and embeds them in `VoxPad.exe`. To reuse the local dependency cache without network access, run `.\build.ps1 -Offline`.

To build and run the checks, use a temporary working directory for the generated test images and configuration files.

```powershell
.\build.ps1 -Tests
New-Item -ItemType Directory -Force -Path test-output | Out-Null
Push-Location test-output
..\Tests.exe
..\Tests.exe --profiles
..\Tests.exe --updates
..\Tests.exe --backup
..\Tests.exe --input
..\Tests.exe --games
..\Tests.exe --spells
..\Tests.exe --wow
..\Tests.exe --quick
..\Tests.exe --english
..\Tests.exe --vosk
..\Tests.exe --training
..\Tests.exe --sprache
..\Tests.exe --signal
Pop-Location
```

These checks use synthetic audio and simulated key events. They do not activate the microphone or type into another program. Audio tests require installed Windows desktop voices. The last two checks also require Windows speech recognition for the languages under test. After running the WoW, quick start and backup tests, run `lua5.1 tests/WowAddon.lua addon/VoxPad/VoxPad.lua test-output/TestWowData.lua test-output/TestWowAuto.lua test-output/TestWowQuick.lua test-output/QuickAll-de.lua test-output/Classes-de.lua test-output/Nine-de.lua test-output/Classes-en.lua test-output/Nine-en.lua test-output/RestoredBindings.lua test-output/RestoredCharacter.lua test-output/RestoredChanged.lua` from the repository root to exercise the add-on against simulated WoW services.

An optional network test, `..\Tests.exe --live-update`, downloads and verifies the latest public release in a temporary directory. It does not install or run the downloaded EXE.

See [Third-party notices](THIRD_PARTY_NOTICES.md) for the Vosk models, API and runtime components.
