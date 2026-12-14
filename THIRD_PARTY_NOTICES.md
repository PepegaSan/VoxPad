# VoxPad third-party notices

VoxPad embeds the following unmodified upstream archives. The build downloads them from their publishers and checks their SHA-256 digests. The hashes and exact download URLs are in [build.ps1](https://github.com/PepegaSan/VoxPad/blob/main/build.ps1). Users of the prebuilt release do not need to fetch them separately.

## Vosk and speech models

- [Vosk API 0.3.45](https://pypi.org/project/vosk/0.3.45/) by Alpha Cephei. The Windows x64 wheel provides `libvosk.dll` and the runtime DLLs listed below. [API source and Apache 2.0 license](https://github.com/alphacep/vosk-api/blob/master/COPYING).
- [Vosk small speech models](https://alphacephei.com/vosk/models), US English `vosk-model-small-en-us-0.15` and German `vosk-model-small-de-0.15`. Copyright 2020 Alpha Cephei Inc. Both models are distributed under the Apache License 2.0. Their original README files are included in the respective model folders.

## Windows runtime components

- `libgcc_s_seh-1.dll` and `libstdc++-6.dll` are GCC runtime components. See [GCC licensing](https://gcc.gnu.org/onlinedocs/libstdc++/manual/license.html), [GCC source](https://gcc.gnu.org/git.html), the GNU GPL v3 and GCC Runtime Library Exception 3.1.
- `libwinpthread-1.dll` comes from [mingw-w64 winpthreads](https://github.com/mingw-w64/mingw-w64/tree/master/mingw-w64-libraries/winpthreads). See Winpthreads.txt for its copyright and permission notices.

The [third-party](https://github.com/PepegaSan/VoxPad/tree/main/third-party) folder contains Apache-2.0.txt, GPL-3.0.txt, GCC-Runtime-Exception.txt and Winpthreads.txt. The app extracts these texts alongside this file when Vosk is first used. These notices concern the named third-party components.
