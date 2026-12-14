# VoxPad

**Offline voice commands for Windows games and apps.** Say “four” to tap **4**. Say “forward” to hold **W**, add “right” for **W + D**, then say “stop” to release both keys. You can change the words, keys and hold times.

[**Download VoxPad.exe for Windows x64**](https://github.com/PepegaSan/VoxPad/releases/latest/download/VoxPad.exe) · [SHA-256 checksum](https://github.com/PepegaSan/VoxPad/releases/latest/download/VoxPad.exe.sha256) · [Release notes](https://github.com/PepegaSan/VoxPad/releases/latest)

**New in 1.7.0** · [Save and restore all your profiles and voice training](#back-up-and-restore) in one file. VoxPad can [reconnect after an audio interruption](#microphone-interruptions) and shows why listening stopped.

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

**Say “stop” to release all keys and keep listening.** Say “microphone off” or press **F8** to release keys and stop listening. If F8 is already assigned, check the hint below the microphone button for the available shortcut.

In-game chat is part of the same window. Stop the microphone before typing. Speech recognition can make mistakes and has a short delay. Test your commands before relying on them. Some games restrict or ignore simulated input. Check your game's rules before using VoxPad.

## Game profiles

1. Stop listening. Next to **Profile**, choose **+ New profile** and give it a name.
2. Select a running game window or type its executable filename, such as `ExampleGame.exe`. Select the game itself if it also has a launcher.
3. Keep the copy option checked to start with your current commands, or clear it for a blank list. **Save** opens the new profile. Changes to the copy are independent of the original.
4. Choose **New command**. For example, if you use **Shift + 4** for a healing ability, enter “heal”, choose **4** and **Tap**, then check **Shift**. Pick the binding you actually use. VoxPad does not read the game's action bar.
5. Try it in **Test mode**. In **Game mode**, choose the game window and check the profile name. Start the microphone and switch to that exact window.

**To switch characters**, create a profile called “Druid”, then choose **+ New profile** again. Keep the same EXE, name the new profile “Mage” and add your own spells. To switch, stop the microphone, select the character in **Profile** and start listening again. The selected game window stays in place. VoxPad remembers your last choice for each game and language when you next select its window. It does not detect your character.

<details>
<summary>Preview the profile editor</summary>

![Creating an Adventure profile for ExampleGame.exe](docs/game-profile.png)

</details>

The app starts in **Default**. Games without a linked profile use Default. Each profile needs a distinct name within its game. Two installations with the same EXE name share the same list of profiles. Only the specific foreground window you selected can receive a press. Switching away releases held keys.

Use the pencil button to rename, relink or delete a game profile. Profiles share voice training within the same language and prefix setting. A trained word is active only if it is in the current command list. The same phrase can trigger different keys for each character.

## Keyboard shortcuts

Choose a single key and add any combination of **Shift**, **Ctrl** and **Alt**. The editor previews the resulting shortcut before you save. In German, Ctrl is labeled **Strg**. For the German command “Verjüngung”, select **4**, **Tippen** and **Shift** to send **Shift + 4**.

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
| microphone off | Mikrofon aus | Release all keys and stop listening |

You can combine perpendicular directions. If W and D are held, say “right” again to release D and keep W down. Opposite directions replace each other.

VoxPad can process up to six identical commands spoken together. “Four four” taps 4 twice. If D is free, “right right” presses and releases it. A focus change cancels pending repeats. A short pause between commands helps the recognizer separate them.

With the prefix off, try **“number four”**, **“number five”** or **“move right”**. German examples include **“Nummer vier”**, **“Nummer fünf”**, **“Nummer sechs”** and **“nach rechts”**. These alternatives only work for commands already in your list. Custom phrases take priority.

## Customize your controls

Stop the microphone to edit a row or choose **New command**. Spell out numbers. You can map several phrases to the same key.

- **Tap** sends a short press.
- **Hold** keeps the key down until you repeat the command, say “stop” or leave the target window.
- **Timed** actions last from 0.5 to 30 seconds. For example, assign “short walk” to W for 3 seconds.

Enable **Require “key” before commands** to say “key four” instead of “four”. In German the prefix is “Taste”. Both stop commands work without the prefix.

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

VoxPad compares each round separately and looks for two close matches within the same round. Training a second phrase on the same key keeps the two phrases separate. More examples can help with variations in pronunciation. Accuracy can still vary, especially with background noise.

## Back up and restore

VoxPad saves changes locally as you make them. To copy everything to another PC or keep a separate backup, stop listening and choose **Backup** next to **Profile**.

1. Select **Save everything** and choose where to save the ZIP. VoxPad checks the file after writing it. Both languages, default commands, game profiles, shortcuts, last profile choices per game, microphone and recognition settings, update preference and all saved training rounds are included.
2. To restore, choose **Load backup** and select your ZIP. Review the counts of game profiles, commands and training samples. Cancelling leaves the current data intact.
3. **Replace now** replaces the data for **both** languages. Profiles and training absent from the backup are removed from the active configuration. VoxPad saves the previous data first under `%LOCALAPPDATA%\SprachTaste\Backups`. Use **Load backup** to restore a previous copy. After a restore, check your microphone and profile in **Test mode**.

Keep the ZIP private. It is unencrypted and can contain personal voice features, game names and bindings. Load only backups you trust. Checksums detect damaged files and do not verify who created them. Backups exclude recordings, program files, speech models and other backups. If you delete a voice pattern in VoxPad, copies in existing backup files remain until you remove those files.

<details>
<summary>Preview the backup panel</summary>

![Backup options to save everything to a ZIP file or load an existing backup](docs/backup.png)

</details>

## Microphone interruptions

Test and game modes have no inactivity timer. A quiet audio stream keeps listening active. Losing focus releases the keys and waits for the selected window. Closing the selected game window stops listening.

If the input stops delivering audio buffers for 2.5 seconds or the audio connection breaks, VoxPad releases its keys, discards pending repeats and makes up to three reconnect attempts. It looks for a unique match for the original input name and never falls back to another microphone. Say a fresh command after the connection returns.

Use the stop button or **F8** to cancel recovery. A deliberate stop, an engine error or closing the game does not trigger a restart. The time and reason for a stop appear under the microphone meter. Voice training has its own one-minute timeout without an accepted example.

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

Existing single-key bindings and training continue to work in 1.6. Older versions cannot open profiles containing shortcuts. Keep a copy of your settings if you plan to downgrade.

At startup, VoxPad checks the [latest stable GitHub release](https://github.com/PepegaSan/VoxPad/releases/latest) in the background. A newer version appears at the top of the window. To check manually or switch off startup checks, stop the microphone and open **Updates**. Speech recognition still works without an internet connection.

Choose **Install update** to download and install the new version. Keep VoxPad in a folder you can write to. The updater checks the version, size and SHA-256 hash against GitHub's release metadata and the checksum file. These checks rely on the same GitHub repository. The EXE is unsigned. VoxPad restarts in test mode with the microphone off.

The installer replaces only the program file. If it cannot launch the new EXE, it attempts to restore the previous one. If an update fails, you can still download the EXE manually.

## Privacy and local data

VoxPad processes speech locally. It keeps temporary audio buffers in memory and does not save recordings or send speech to a server. Selecting a microphone does not change Windows settings.

When you save training, VoxPad stores numerical voice features and the corresponding phrases locally in files named `Patterns.*.dat` under `%LOCALAPPDATA%\SprachTaste`. Treat them as personal data. To clear all training, close the app and remove just those pattern files.

Update checks contact GitHub without a personal access token. They do not send your bindings, game names, voice patterns or audio.

Data stays in `%LOCALAPPDATA%\SprachTaste`. German default commands use `Befehle.xml`, English default commands use `Commands.en.xml`, and `language.txt` stores the language selection. Game profiles live under `Profiles\de` and `Profiles\en`. Each language's `selected.txt` remembers the last profile IDs for games with multiple profiles. The update preference is stored in `update-check.txt`. The Vosk subfolder holds the runtime, extracted models and third-party notices.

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
..\Tests.exe --english
..\Tests.exe --vosk
..\Tests.exe --training
..\Tests.exe --sprache
..\Tests.exe --signal
Pop-Location
```

These checks use synthetic audio and simulated key events. They do not activate the microphone or type into another program. Audio tests require installed Windows desktop voices. The last two checks also require Windows speech recognition for the languages under test.

An optional network test, `..\Tests.exe --live-update`, downloads and verifies the latest public release in a temporary directory. It does not install or run the downloaded EXE.

See [Third-party notices](THIRD_PARTY_NOTICES.md) for the Vosk models, API and runtime components.
