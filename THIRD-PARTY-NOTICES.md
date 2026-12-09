# Third-party notices

NetRumble for Unity contains code, values, art and sounds from the projects below. Each project keeps its copyright and license notice here.

NetRumble for Unity contains one music track, `OneStepBeyond.mp3`, from [XBOX MonoGame NetRumble](#xbox-monogame-netrumble). It contains two font files. The screens draw with Selawik, from XBOX MonoGame NetRumble. Their first fallback is the system font Segoe UI, which they ask the device for by name. Their last fallback is LiberationSans, which comes with the [TextMeshPro Essential Resources](#textmeshpro-essential-resources). Other text uses the font that the Unity runtime itself includes.

## XBOX MonoGame NetRumble

- Project: [XBOX MonoGame NetRumble](https://github.com/microsoft/XBOX-MonoGame-NetRumble)
- Source commit: `ff49202f799f84f45534acfbe6a3c806d84bbdbc`
- Use: the game core and the match network in `Assets/NetRumble/Core/`, and the platform result type and the network interfaces in `Assets/NetRumble/Platform/`, are ported from its `src/NetRumble.Core` and `src/NetRumble.Platform` folders. The identity and save interfaces in `Assets/NetRumble/Platform/` are ported from its `src/NetRumble.Platform` folder. Retained connection messages in `Assets/NetRumble/Text/EnglishText.cs` include text from its `src/NetRumble.Platform.Lan/LanPartyService.cs`. The game layer in `Assets/NetRumble/Game/` is ported from its `src/NetRumble.Game` folder: `Gameplay/`, `Fx/`, `Audio/AudioManager.cs` and `Content/AssetRegistry.cs`. The look of the screens in `Assets/NetRumble/Screens/` follows its `UI/` folder: the colours, the text sizes, the panels, the widgets and the button prompts. The Practice HUD in `Assets/NetRumble/Development/Practice/` follows its `UI/Screens/GameplayScreen.cs`. The first line of each ported file names its source files.
- Art and sounds: the 29 gameplay textures in `Assets/NetRumble/Game/Resources/NetRumble/Textures/Gameplay/` and the 13 sound effects in `Assets/NetRumble/Game/Resources/NetRumble/Audio/` are copied unchanged from its `src/NetRumble.Game/Content/Textures/Gameplay/` and `src/NetRumble.Game/Content/Audio/` folders.
- Music and menu sounds: `Assets/NetRumble/Game/Resources/NetRumble/Audio/Music/OneStepBeyond.mp3`, and `Menu_Scroll.wav` and `Menu_Select.wav` in `Assets/NetRumble/Game/Resources/NetRumble/Audio/Menu/`, are copied unchanged from its `src/NetRumble.Game/Content/Audio/Music/` and `src/NetRumble.Game/Content/Audio/Menu/` folders (SHA-256 compared). That project gives no separate author or license for the music track. It ships the track under its MIT license.
- Screen art: the 28 textures in `Assets/NetRumble/Screens/Resources/NetRumble/UI/` (`Controller/`, `Loading/`, `LobbyBackground/`, `Logo/`, `Microphone/`, `ReadyUp/` and `Shape/`) are copied unchanged from its `src/NetRumble.Game/Content/Textures/UI/` folder (SHA-256 compared). That project says that its controller glyphs are placeholders, not the certification-compliant art of the XBOX design guidance (its `docs/feature-support.md` and `docs/known-gaps.md`). Replace them before a submission. The logos include `Logo_Xbox.png` and `Logo_PlayFab.png`, which are Microsoft brand marks. The main menu and the sign-in screen show `Logo_Xbox.png` and `Logo_NetRumble.png`. No screen shows `Logo_PlayFab.png`. No store logo is copied.
- Font: `Assets/NetRumble/Screens/Resources/NetRumble/UI/Fonts/selawk.ttf` (Selawik) is copied unchanged from its `src/NetRumble.Game/Content/Fonts/selawk.ttf`. License: SIL Open Font License, version 1.1. The license text ships next to the font, as `Assets/NetRumble/Screens/Resources/NetRumble/UI/Fonts/Selawik-LICENSE.txt`. Its copyright line: "Copyright 2015, Microsoft Corporation (www.microsoft.com), with Reserved Font Name Selawik. All Rights Reserved. Selawik is a trademark of Microsoft Corporation in the United States and/or other countries."
- License of the other files: MIT

```text
MIT License

Copyright (c) Microsoft Corporation.

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## XBOX Godot NetRumble

- Project: [XBOX Godot NetRumble](https://github.com/microsoft/XBOX-Godot-NetRumble)
- Source commit: `6db9e8e22d333535aed0ab69d0e5cdb9613832da`, and `7f81cbb8cb43805c039818a60f470d84fcfd4ecb` for the shell images
- Use: the game values and rules in `Assets/NetRumble/Core/` follow this project: constants, tuning values, enumerations, the weapon and pickup tables, the network message set, the admission rules, the lobby keys and the texts that tell a player why a join failed. The save file names, the save results and their texts in `Assets/NetRumble/Platform/`, and the retained connection messages in `Assets/NetRumble/Text/EnglishText.cs`, follow it too. In the game layer in `Assets/NetRumble/Game/`, the input actions, the audio buses, the randomised fire sounds, the positional sound effects and the record and settings files follow it too. Where the look or the feel of the match in MonoGame differs, the game layer follows this project: the contrails, the effect scenes, the rocket smoke, the view flash, the shot colours, the draw order, the camera and the move and fire vectors. Some files are ported from its scripts and scenes, and their first line names the source. The lit body shader, `Assets/NetRumble/Game/Resources/NetRumble/Shaders/NetRumbleLitBody.shader`, is ported from its `assets/shaders/space_object.gdshader`, and `Assets/NetRumble/Game/Rendering/BodyLighting.cs` holds the values of its two lighting materials in `assets/materials/`.
- Art and sounds: this project holds byte-identical copies of the textures and the sounds that come from XBOX MonoGame NetRumble, in its `assets/textures/Gameplay/` and `assets/audio/` folders (SHA-256 compared).
- Values of the game configuration: `Assets/GameConfig/MicrosoftGameConfig.mgc` uses the package identity, the publisher, the title ID, the MSA app ID and the publisher display name of its `MicrosoftGame.config`, for the multiplayer tests on its titles.
- Shell images: the five images of the shell visuals in `Assets/GameConfig/`, and their copies in `Assets/GameConfig/en-US/`, are copied unchanged from its `storelogos/` folder (SHA-256 compared). `StoreLogo.png` is its `StoreLogo.png`, `Square44x44Logo.png` is its `SmallLogo.png`, `Square150x150Logo.png` is its `Logo.png`, `Square480x480Logo.png` is its `LargeLogo.png`, and `SplashScreenImage.png` is its `SplashScreen.png`.
- README art: `docs/images/netrumble-banner-dark.png` and `docs/images/netrumble-banner-light.png` are copied unchanged from its `docs/images/` folder (SHA-256 compared). `docs/images/unity_netrumble_hero.png` is its `docs/images/godot_netrumble_hero.png` with a new title. The screenshot in it shows the sign-in screen of this project.
- License: MIT

```text
MIT License

Copyright (c) Microsoft Corporation.

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## PlayFab SDK for Unity

- Project: [PlayFab SDK for Unity](https://github.com/PlayFab/PlayFabSDK_Unity), the package `microsoft.playfab.sdk`, version 4.0.0
- Source commit: `3279a475adac60bb4379888f2f9842e1084937df`, the tag `v4.0.0`
- Use: `Packages/microsoft.playfab.sdk` is a copy of that repository at the source commit, with its `.meta` files. Unity takes it as an embedded package. The copy is the same as the source commit, byte for byte. The source commit is the official PlayFab release 4.0.0. [`tools/release-dependencies.json`](tools/release-dependencies.json) records the source commit and the Git tree ID of the copy.
- License: MIT. The license text ships in the copy, as `Packages/microsoft.playfab.sdk/LICENSE.txt`.

```text
MIT License

Copyright (c) 2023 PlayFab

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## Microsoft GDK Tools for Unity

- Project: Unity's package `com.unity.microsoft.gdk.tools`, version 1.7.0
- Use: `Assets/GameConfig/Resources.resw` is the template `Resources.resw` from the `ProjectMetadata` folder of the package, with `en-US` in place of its language placeholder. `Assets/GameConfig/en-US/Resources.resw` is a copy of it. The command "Generate Shell Visuals Resources" of the package makes these files. `Assets/GameConfig/Resources.pri` holds their strings.
- License: Unity Companion License

```text
com.unity.microsoft.gdk.tools copyright © 2024 Unity Technologies

Licensed under the Unity Companion License for Unity-dependent projects--see [Unity Companion License](http://www.unity3d.com/legal/licenses/Unity_Companion_License).

Unless expressly provided otherwise, the Software under this license is made available strictly on an “AS IS” BASIS WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED. Please review the license for details on these and other terms and conditions.
```

## TextMeshPro Essential Resources

- Project: Unity's package `com.unity.ugui`, version 2.0.0: its file `Package Resources/TMP Essential Resources.unitypackage` (941,722 bytes, SHA-256 `58564EC64CEF8A8CEA3D0B8FFB5E6FECF4176D544A2F6A29A2B43A0A33256431`)
- Use: the 37 files in `Assets/TextMesh Pro/` and their `.meta` files are the files of that package, unchanged. TextMeshPro needs its settings asset and its shaders to make a font.
- Font: `Assets/TextMesh Pro/Fonts/LiberationSans.ttf`, and the font assets and materials in `Assets/TextMesh Pro/Resources/Fonts & Materials/` that are made from it. The screens use these font assets as their fallback font. License: SIL Open Font License, version 1.1. The license text ships next to the font, as `Assets/TextMesh Pro/Fonts/LiberationSans - OFL.txt`. Its copyright lines: "Digitized data copyright (c) 2010 Google Corporation with Reserved Font Arimo, Tinos and Cousine. Copyright (c) 2012 Red Hat, Inc. with Reserved Font Name Liberation."
- Sprites: `Assets/TextMesh Pro/Sprites/EmojiOne.png` and `EmojiOne.json`, and the sprite asset `Assets/TextMesh Pro/Resources/Sprite Assets/EmojiOne.asset` that is made from them. They ship with `Assets/TextMesh Pro/Sprites/EmojiOne Attribution.txt`, which says: "This sample of beautiful emojis are provided by EmojiOne <https://www.emojione.com/> Please visit their website to view the complete set of their emojis and review their licensing terms." EmojiOne's own licensing terms apply to them. NetRumble's code uses no sprite of them. TextMeshPro's settings make them the default sprite asset, with emoji support on, so a text with an emoji can show one.
- License of the other files: Unity Companion License

```text
uGUI Copyright © 2015-2020 Unity Technologies ApS ("**_Unity_**")

Licensed under the Unity Companion License for Unity-dependent projects (see https://unity3d.com/legal/licenses/unity_companion_license).

_Unless expressly provided otherwise, the Software under this license is made available strictly on an “AS IS” BASIS WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED. Please review the license for details on these and other terms and conditions.
```
