# VoxPad

**Offline voice commands for Windows games and apps.** Say “four” to tap **4**. Say “forward” to hold **W**, add “right” for **W + D**, then say “stop” to release both keys. You can change the words, keys and hold times.

[**Download VoxPad.exe for Windows x64**](https://github.com/PepegaSan/VoxPad/releases/latest/download/VoxPad.exe) · [Release notes and checksums](https://github.com/PepegaSan/VoxPad/releases/latest)

![VoxPad in English test mode with the input selector, recognition threshold, and the twelve default voice commands](docs/voxpad.png)

## Install and try it

1. On a 64-bit Windows 10 or 11 PC with .NET Framework 4.7.2 or newer, download **VoxPad.exe** from [Releases](https://github.com/PepegaSan/VoxPad/releases). The standalone app includes both speech models. It needs no installer, Python, account or API key.
2. Save the EXE in a folder you want to keep and open it. This release is unsigned. The microphone is off and **Test mode** is selected at launch.
3. Choose **English** or **Deutsch** in the top-right menu. The menu controls both the interface and the spoken commands. Each language keeps its own command list and settings. Stop the microphone before switching.
4. Choose your microphone at the top. A virtual input such as NVIDIA Broadcast works as an input device. Start with **Vosk**, which runs locally and can work offline.
5. Click **Start microphone**. The first start unpacks the selected speech model. Say **“four”** once and pause briefly. Look for **MATCH 1** and **4**. Test mode displays the result without sending any keys.

If the download page offers a source archive, use the separate **VoxPad.exe** asset to run the app. A SHA-256 checksum is also listed on the release page.

## Use it in a game

Open your game first. Stop the microphone, select **Game mode**, pick the game window, start the microphone and switch to the game. Use the refresh button if the window is missing. VoxPad checks the foreground window before sending each press and releases held keys when you switch away.

**Say “stop” to release all keys and keep listening.** Say “microphone off” or press **F8** to release keys and stop listening. If F8 is already assigned, check the hint below the microphone button for the available shortcut.

In-game chat is part of the same window. Stop the microphone before typing. Speech recognition can make mistakes and has a short delay. Test your commands before relying on them. Some games restrict or ignore simulated input. Check your game's rules before using VoxPad.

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

## Customize your controls

Stop the microphone to edit a row or choose **New command**. Spell out numbers. You can map several phrases to the same key.

- **Tap** sends a short press.
- **Hold** keeps the key down until you repeat the command, say “stop” or leave the target window.
- **Timed** actions last from 0.5 to 30 seconds. For example, assign “short walk” to W for 3 seconds.

Enable **Require “key” before commands** to say “key four” instead of “four”. In German the prefix is “Taste”. Both stop commands work without the prefix. New key presses are blocked while Ctrl, Alt or a Windows key is held.

## Troubleshooting

| Symptom | What to check |
| --- | --- |
| The meter stays flat when you speak | Check the selected input and Windows microphone access for desktop apps. Refresh the input list. If you use a virtual microphone, try the physical one for comparison. |
| The meter moves but the key does not appear | Check the language and prefix switch. Say one command, then pause. Try a longer phrase. The message under the meter describes the latest sound, while the match panel retains the last recognized command. |
| The app reports a match below the threshold | Reduce the threshold slightly and retest. Lowering it cannot recover a word the recognizer never matched. |
| Unexpected commands trigger | Try a more distinct phrase, enable the prefix or raise the threshold. A high score is not a guarantee of accuracy. |
| Vosk reports an unknown word | Use a different word or select the **Windows** engine. The latter requires the corresponding Windows desktop speech recognizer for US English or German (Germany). |
| Keys show up in test mode but not in the game | Select the correct game window, start game mode and focus that window. The application may not accept simulated input. |

## Privacy and updates

VoxPad processes speech locally. It keeps temporary audio buffers in memory and does not save recordings or send speech to a server. Selecting a microphone does not change Windows settings.

To update, close VoxPad and replace the EXE. For compatibility with earlier versions, data stays in `%LOCALAPPDATA%\SprachTaste`. German commands use `Befehle.xml`, English commands use `Commands.en.xml`, and `language.txt` stores the language selection. The Vosk subfolder holds the runtime, extracted models and third-party notices. To reset a language, close VoxPad and rename its XML file.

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
..\Tests.exe --english
..\Tests.exe --vosk
..\Tests.exe --sprache
..\Tests.exe --signal
Pop-Location
```

The first two checks cover key state, configuration and language switching. Audio checks use installed Windows desktop voices. The last two also require Windows speech recognition for the languages under test. The tests use synthetic audio and simulated key events, so they do not activate the microphone or type into another program.

See [Third-party notices](THIRD_PARTY_NOTICES.md) for the Vosk models, API and runtime components.
