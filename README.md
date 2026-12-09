# MultiZone

MultiZone is a research prototype of a mixed reality workspace on Apple Vision Pro for small remote teams. In current tools, a shared window appears as soon as the sender shares it, in a default place or in the same place for everyone. It can then cover the receiver's own windows. In MultiZone, people share zones, which are groups of windows in a layout. Each receiver decides where and when a shared zone appears in their own room, and an AI agent suggests a place.

MultiZone extends DuoZone (paper: [arXiv:2511.15676](https://arxiv.org/abs/2511.15676), code: [Duozone-OSS](https://github.com/iamgeorge/Duozone-OSS)), a window manager for one person on Vision Pro, by adding zone members, sharing, and the agent to DuoZone's zones and their six layouts.

The prototype shows one person's view. You are Alice, and her teammates Bob and Carol are simulated in the same app. The agent follows fixed rules and does not use a language model. The app is built with Unity and PolySpatial, which is Unity's set of packages for visionOS apps. It runs in the Unity Editor, or on the headset through Play to Device, which streams the running scene from the Editor to the headset.

## What you need

### Devices

- A Mac with Apple silicon (M1 or later) and macOS Ventura 13 or later, because PolySpatial needs Apple silicon.
- An Apple Vision Pro, either the 2024 model with the M2 chip or the 2025 model with the M5 chip, with the latest visionOS update. Without a headset, you can use the Unity Editor or Apple's visionOS simulator.
- A Wi-Fi network on which the Mac and the headset can reach each other.
- About 2.5 GB of disk space for the project's `Library` folder, where Unity keeps its imported files, plus space for Unity and Xcode.

### Accounts

- A Unity account in Unity Hub, with a license that includes the Unity Pro Editor (see "Unity license").
- An Apple Account on the headset, to install the Play to Device host app through TestFlight, which is Apple's app for test versions of apps. No paid membership is needed.
- For a standalone build only, an Apple Account in Xcode. A free account works, but the apps it installs stop opening after 7 days.

### Software

| Software | Version | Notes |
| --- | --- | --- |
| Unity Hub | Latest | Installs Unity and opens projects |
| Unity Editor | 6000.3.19f1, Apple silicon build | With the visionOS Build Support module |
| Rosetta 2 | Any | Unity lists it as required on Apple silicon |
| PolySpatial | 3.4.1 | Three packages that Unity downloads |
| Unity Play to Device Host | 3.4.1 | The app on the headset, which must match PolySpatial exactly |
| Xcode | 16 or later | Only for the simulator and for standalone builds |

`Packages/manifest.json` lists every package. PolySpatial 3.4.1 brings in `com.unity.xr.visionos` 3.4.1, AR Foundation 6.3.5, XR Hands 1.7.3, and XR Plug-in Management 4.5.4.

### Unity license

PolySpatial needs a Unity license that includes the Unity Pro Editor. Without one, Unity shows a dialog titled "Pro License Required" and removes the PolySpatial packages, and the project then stops compiling, even for use with a mouse.

The following licenses work:

- Unity Pro, Unity Enterprise, and Unity Industry.
- The free Unity Student plan (https://unity.com/products/unity-student), which includes the Unity Pro Editor for one year at a time. MultiZone was developed with the Student plan.
- The free Unity Educator plan (https://unity.com/education), which also lists the Unity Pro Editor. Nobody has tried MultiZone with it yet.

Unity Personal doesn't work, and neither does the Education Grant License for lab computers.

## Installing

1. Install Unity Hub from https://unity.com/download, sign in, and activate your license. The Licenses page of Unity Hub's settings shows the active license.
2. If the Mac doesn't have Rosetta 2, run `softwareupdate --install-rosetta --agree-to-license` in Terminal.
3. Install Unity 6000.3.19f1 with the visionOS Build Support module. On https://unity.com/releases/editor/whats-new/6000.3.19f1, click Install to open 6000.3.19f1 (changeset 7689f4515d75) in Unity Hub, and tick visionOS Build Support. To add the module to a copy you already have, open Installs in Unity Hub, select Manage next to 6000.3.19f1, and choose Manage modules.
4. Clone the repository to a disk formatted as APFS, such as the Mac's internal disk. Unity crashes when its `Library` folder is on an exFAT or FAT drive. If the project must stay on such a drive, close Unity and run `bash setup-library.sh` in the project folder once. The script makes `Library` a link to a folder on the internal disk.
5. In Unity Hub, choose Add > Add project from disk, and open the project folder with 6000.3.19f1. The first open downloads the packages and imports the project, which takes several minutes.
6. Open File > Build Profiles, select visionOS, and click Switch Platform. A new clone opens on macOS, because Unity keeps the active platform in `Library`, which git leaves out. The menu Window > Play To Device appears only after the switch.
7. Choose MultiZone > Recompile Scripts Only After Play Ends once. It sets the Editor preference Script Changes While Playing to Recompile After Finished Playing, because PolySpatial stops working when scripts reload during Play.
8. On the Mac, turn on Unity Hub, and Unity if it is listed, in System Settings > Privacy & Security > Local Network. If macOS asks whether Unity may accept incoming connections, click Allow.

The project already has the other settings that Play to Device needs. For example, App Mode in Edit > Project Settings > XR Plug-in Management > Apple visionOS is RealityKit with PolySpatial, so the headset draws the app with RealityKit, Apple's 3D renderer. MultiZone > Check Play to Device Setup checks every such setting and writes the results in the Console.

## Running in the Editor without a headset

1. In the Project window, double-click `MultiZone Part 1` or `MultiZone Part 2` in `Assets/MultiZone/Scenes/`. Play runs the open scene.
2. If you have used Play to Device on the Mac before, set Connect on Play to Disabled in Window > Play To Device > Play To Device.
3. Press Play. The Game view shows the room from a fixed camera, drawn by Unity's renderer instead of visionOS.

The mouse takes the place of your hand. A click is a pinch, and a drag with the left button is a pinch that moves. To open the menu, hold the left button still on empty space until the ring under the pointer fills, and click empty space to close it. While you drag a window or a zone, scroll up to push it away and scroll down to pull it closer.

In Part 2 the camera doesn't turn, so the agent's suggested places can be outside the Game view. Choose "I'll place it", or change the Y rotation of Main Camera in the Inspector during Play.

## Running on Apple Vision Pro with Play to Device

With Play to Device, the app's code runs in the Editor on the Mac, and an app on the headset, Unity Play to Device Host, draws the scene with RealityKit. Your pinches and hand joints go back to the Editor. You need neither Xcode nor Developer Mode for Play to Device. Unity's guide is at https://docs.unity3d.com/Packages/com.unity.polyspatial.visionos@3.4/manual/PlayToDevice.html.

### Installing the host app on the headset

The version of the host app must equal the PolySpatial version, which is 3.4.1.

1. On the headset, install TestFlight from the App Store.
2. Open https://testflight.apple.com/join/15PwZO6I in Safari, accept the invitation, and install Unity Play to Device Host. Unity's PolySpatial 3.0 documentation gives the link for PolySpatial 2.x and later.
3. In TestFlight, tap Unity Play to Device Host and check its version. If it isn't 3.4.1, tap Previous Builds, tap 3.4.1, and tap Install.

TestFlight keeps each build for up to 90 days after Unity uploads it. If it no longer offers 3.4.1, see the item on the host version under "Troubleshooting".

### Network

The Mac and the headset must be on the same network, and the network must let devices reach each other. The host app announces itself on UDP port 9877, and the Editor connects to it on TCP port 9876. Campus and guest Wi-Fi networks often block traffic between devices. If yours does, a home router or a phone's Personal Hotspot may work.

### Connecting and pressing Play

1. Open Unity Play to Device Host on the headset, and keep its window in front of you. If it asks to use your hands or the local network, allow it.
2. In Unity, with the platform set to visionOS, open a scene, and open Window > Play To Device > Play To Device.
3. Under Available Connections, wait for the headset to appear, and tick Connect. The App Version column shows the version of the host app.
4. If the headset doesn't appear, open Advanced Settings. Under Direct Connection, enter a Name, the headset's IP address as Host IP, and 9876 as Port. Click Add Device and tick Connect. The headset shows its IP address in Settings > Wi-Fi, under the info button next to the network.
5. Set Connect on Play to Enabled, and press Play. A progress bar shows while the Editor connects. Press Play again to stop.

During Play you can pinch on the headset and use the mouse in the Game view. Once the headset has seen your hands, empty space no longer takes mouse presses, so the fist opens the menu until you stop Play. On the headset, visionOS chooses where the scene's origin is, so look around if you see nothing. In Part 2, "My desk" opens about 1.5 m in front of the point where the host app started its space.

Unity keeps the connection list and Connect on Play for each user in `UserSettings/`, which git leaves out. Each time the Editor loads the scripts, the project's `MZPlayToDeviceSpeed` script turns Limit Frames Per Second on at 60 and Dynamically Adjust FPS off, which keeps the delay short.

### Limits of Play to Device

The Mac and the Editor must keep running during Play, and the speed depends on the network. To judge speed on the headset alone, you need a standalone build. If you tick several headsets, they all show the same view, which is Alice's.

### Using the visionOS simulator

Apple's visionOS simulator can stand in for the headset. It needs Xcode and a simulator copy of the host app.

1. Add the visionOS simulator in Xcode > Settings > Components, or run `xcodebuild -downloadPlatform visionOS`.
2. Download `PlayToDeviceHost-3.4.1.zip` from Unity's Google Drive folder, https://drive.google.com/drive/folders/1ZmWoS6NhrrmvabYia79hlvbyPV1mUN2p, and unzip it.
3. Open the simulator with Xcode > Open Developer Tool > Simulator, drag `PlayToDeviceHost.app` into its window, and open the app.
4. In the Play To Device window, tick Connect for the simulator, set Connect on Play to Enabled, and press Play.

A click in the simulator acts as a pinch. The simulator has no hand tracking, so the fist can't open the menu there. Open the menu with the mouse in the Editor's Game view instead, as in "Running in the Editor without a headset".

## Building to the headset with Xcode (optional)

A standalone build runs on the headset without the Mac. So far the system has run on the headset only through Play to Device, so the steps below follow Unity's and Apple's documentation and haven't been tried with MultiZone.

1. Open File > Build Profiles and select visionOS. The project's Target SDK setting is already Device SDK, which a build for the headset needs. Simulator SDK is only for a build that runs in the simulator.
2. In Edit > Project Settings > Player, on the visionOS tab, change the Bundle Identifier `com.example.multizone` to one that your Apple team can sign.
3. Click Build and choose a folder named `Builds` in the project, which git leaves out. Unity writes `Unity-VisionOS.xcodeproj`, and the first build is slow.
4. Open the Xcode project, and sign in under Xcode > Settings > Apple Accounts. In Signing & Capabilities, turn on Automatically manage signing and choose your team.
5. Pair the headset once. With both devices on the same Wi-Fi network with IPv6 on, open Settings > General > Remote Devices on the headset. In Xcode, open Xcode > Open Developer Tool > Device Hub, which older versions call Window > Devices and Simulators. Click +, choose Pair Nearby Device, and enter the PIN that the headset shows.
6. On the headset, turn on Developer Mode in Settings > Privacy & Security, restart, and confirm.
7. Choose the headset as the run destination, and select Product > Run. Allow hand tracking when the app asks.

With a free account, the app stops opening after 7 days. The app opens Part 1, the first scene in File > Build Profiles, and it can't switch scenes. To build an app that opens Part 2, untick Part 1 there.

## Using the system

### The two scenes

Both scenes are in `Assets/MultiZone/Scenes/`, and in both scenes you are Alice.

- `MultiZone Part 1.unity` is the spatial system. You start in an empty room, make zones, open work apps as windows, and share zones with Bob and Carol.
- `MultiZone Part 2.unity` adds a short scripted story and the AI agent. Bob and Carol share zones with you, and each shared zone appears only after you choose a place for it.

The windows show screenshots of work apps, so they don't respond to typing. The people, course, paper, and email addresses in the screenshots are invented.

### Controls on Apple Vision Pro

To press a button, look at it and pinch your thumb and index finger together.

1. To open the menu, raise a hand in front of you with the fingers open, and close it into a fist within about a second, with your thumb off your index finger. The menu appears above your fist.
2. In the menu, "New zone" shows DuoZone's six layouts, and a layout makes an empty zone. "Open app" shows 24 work apps, and an app opens as a window. "Space" switches between your room and two 360 degree photos, "Mountains" and "Lake". The x in the middle closes the menu, and < goes back.
3. To move a window, pinch it or the bar under it, and move your hand. Stretch your arm to push the window away, and bend your arm to pull it closer.
4. While you drag a window over a zone, the cell under the window's center lights up. If you let go there, the window snaps into the cell and is shared with everyone who can see the zone. If you let go elsewhere, the window floats and is private.
5. To move a zone with its windows, pinch the bar under it. To resize a zone or a floating window, drag the round knob at its lower right corner. To resize the cells, drag the short white grips between them.
6. To share a zone that you manage, pinch "..." on its title strip. Under "Share with", pinch Bob or Carol to add or remove the person. "Layout" changes the layout, and "Manager" hands the zone to another person who can see it.
7. To close one of your windows, pinch the x at its top right corner.

### What happens in Part 2

Your private zone "My desk" is open at the start. The agent's messages appear one at a time in a bubble that only you see, and the agent waits about 15 seconds after each answer.

1. About 15 seconds after Play starts, Bob shares his zone "Code review". The agent asks, for example, "Bob shared Code review with you. Put it on your right?" "Put it there" opens the zone beside your desk, and "I'll place it" opens it in front of you.
2. Carol shares "Talk prep" with you and Bob, and the agent suggests the side that you used before.
3. The agent says "The shared talk outline says 15 minutes. Your email says 10. Share your email?" "Share with everyone" moves your Mail window into Talk prep.
4. The agent says "Bob asked for your slides in Code review. Share your Slides there?" "Share Slides" moves your Slides window into Code review.

"Not now" closes a message and changes nothing. A teammate's window says "From Bob" or "From Carol", and only its owner can move it.

## Code structure

`Assets/MultiZone/` holds all of MultiZone's code, scenes, and images. The rest of `Assets/`, `Packages/`, and `ProjectSettings/` hold the Unity project setup, which comes mostly from DuoZone. At the top level, `run-unity.sh` runs Unity without its window, and `setup-library.sh` moves `Library` to the internal disk for a project on an exFAT or FAT drive. `AppShotsSource/` holds the HTML pages of the app screenshots and `render.sh`, which saves the pages as PNGs with Google Chrome. Git leaves out `Library`, `Logs`, `Temp`, `UserSettings`, and `Builds`.

| Folder in `Assets/MultiZone/` | What it holds |
| --- | --- |
| `Runtime/Model/` | Data and rules in plain C#, with no Unity components |
| `Runtime/Space/` | The spatial system that both scenes run |
| `Runtime/View/` | Interface helpers, and the views of an earlier version that no scene uses now |
| `Editor/` | Tools that run only in the Unity Editor |
| `Tests/EditMode/`, `Tests/PlayMode/` | The tests |
| `Scenes/` | The two scenes |
| `Resources/` | The app screenshots and their ASTC copies, a compressed format that Vision Pro reads directly |
| `Generated/` | Sprites and the volume camera configuration, which the scene builder writes |
| `EnvironmentSource~/` | The two 360 degree photos, which Unity skips because the folder name ends in `~` |

An `.asmdef` file in `Runtime/`, `Editor/`, and each test folder makes Unity compile the folder as a separate assembly, which is a compiled library such as `MultiZone.Runtime`.

### Main classes

In `Runtime/Space/`:

- `MZSpaceWorld` is the root component of both scenes. It builds the menu, the zones, the windows, and the agent, and it updates them after each change.
- `MZSpaceMenu` is the menu. `MZSpaceHands` opens it when it reads an open hand followed by a fist, and `MZSpaceAir` opens it on a mouse press held on empty space.
- `MZSpaceZone` draws a zone with its cells, handles, and settings card. `MZSpaceWindow` draws a window that snaps into a cell.
- `MZSpaceEnvironment` shows a 360 degree photo or the real room. `MZSpaceAgent` draws the agent's orb and bubble, and `MZSpaceStory` runs the story of Part 2.

In `Runtime/Model/` and `Runtime/View/`:

- `MZTeamState` holds the people, windows, zones, layouts, and agent messages. Its actions, such as `TryMove` and `SetZoneMembers`, check the rules and then raise `Changed`, and the whole state can be saved to JSON.
- `MZMediator` holds the agent's rules. It compares each person's private windows with the windows shared with that person, and it tells only the owner of the private window.
- `MZSimpleScenario` defines the people, the 24 apps, and the starting state of each scene. `MZScenario` and `MZStory` hold the scripted stories of the earlier version, which the tests still use.
- `MZDragPlane`, ported from DuoZone's `PointerDragPlane`, turns a mouse drag or a pinch into a position in the room.

### How the parts work together

When a scene loads, `MZSpaceWorld` makes an `MZTeamState` from `MZSimpleScenario` and builds the views. Each scene also holds an AR Session for hand tracking and a PolySpatial volume camera in Unbounded mode, which lets visionOS show content anywhere in the room. During a drag, a cell lights up when `MZTeamState.CheckMove` allows the drop. On release, `TryMove` puts the window in the cell, or `Release` takes it out of its zone. Each change raises `Changed`, and `MZSpaceWorld` then updates the views to show what Alice may see.

The model doesn't store where a zone sits in the room, because each receiver places shared zones in their own room. All three people live in one Unity process, so `MZTeamState` stands in for a server that would keep several headsets in step.

### Editor tools

| Menu item | What it does |
| --- | --- |
| MultiZone > Build Scenes | Rebuilds both scenes from code (`MZSceneBuilder`) |
| MultiZone > Check Play to Device Setup | Checks the Play to Device settings (`MZPlatformChecks`) |
| MultiZone > Recompile Scripts Only After Play Ends | Sets Script Changes While Playing to Recompile After Finished Playing |
| MultiZone > Set Play to Device for Speed | Sets the frame limit to 60 and turns off the dynamic frame rate |
| MultiZone > Bake Compressed Screenshots | Makes the ASTC copies of the images again |
| MultiZone > Enable Hand Tracking for Play to Device | Sets the PolySpatial XR loader for Standalone, so Play to Device streams your hands. The project already has it. |

The scene builder overwrites changes made by hand in a scene, so make lasting changes in `MZSceneBuilder` or in the runtime code. The Editor also runs the builder by itself when a scene is missing or out of date. To change a screenshot, edit its page in `AppShotsSource/` and run `zsh AppShotsSource/render.sh <page name>`. The script doesn't update the small copies in `Resources/AppThumbs/`.

## Tests

The project has 108 EditMode tests, which run without Play mode, and 2 PlayMode tests, which play Part 1. All of them pass with Unity 6000.3.19f1 and PolySpatial 3.4.1. In Unity, open Window > General > Test Runner, choose a tab, and click Run All. Set Connect on Play to Disabled first, or a PlayMode run also connects to the headset. The Test Runner saves the PlayMode screenshots in `Temp/MZShots`.

To run the tests from Terminal, close Unity and run the following commands in the project folder:

```
bash run-unity.sh editmode
bash run-unity.sh playmode
```

Put `MZ_TARGET=visionos` in front of a command to switch to the visionOS platform first. If Unity isn't in `/Applications/Unity/Hub/Editor/6000.3.19f1/`, set `UNITY_PATH` to the program `Unity.app/Contents/MacOS/Unity` in your copy. The script writes the logs, the results, and the screenshots to `Logs/batch/`, and it prints a summary.

| Test class | Tests | What it checks |
| --- | --- | --- |
| `MZModelTests` | 22 | The starting state, who sees each zone and window, and that only owners move windows |
| `MZMediatorTests` | 29 | Each rule of the agent and the buttons on its messages |
| `MZSimpleTests` | 23 | The agent's lines, and that no line quotes a window its reader can't see |
| `MZStoryTests` | 12 | The scripted story of the earlier version and the privacy of its messages |
| `MZSpaceStoryModelTests` | 3 | The model side of Part 2 |
| `MZSpaceGeometryTests` | 5 | The cells of every layout |
| `MZSceneTests` | 4 | The saved scenes, the scene list, and PolySpatial's rules for every object |
| `MZInteractionTests` | 4 | The model calls behind dragging and buttons |
| `MZJsonTests` | 3 | Saving the team state to JSON and loading it again |
| `MZButtonTests` | 3 | Ignoring a second click within 0.25 seconds |
| `MZSpaceTests` (PlayMode) | 2 | Part 1 from the menu to a shared zone, with a screenshot after each step, and the mouse opening the menu without a headset |

`Tests/EditMode/MZRunTestsInEditor.cs` is a helper for development. It runs the tests in the open Editor when `Temp/mz-run-tests.txt` appears with the word `EditMode` or `PlayMode`, and it writes the results to `Temp/mz-test-results.txt`.

## Troubleshooting

- Unity shows "Pro License Required" when the project opens. Activate a Pro, Student, or Educator license, and close Unity. Then restore the packages with `git checkout Packages/manifest.json Packages/packages-lock.json`, and open the project again.
- The menu Window > Play To Device is missing. Switch the platform to visionOS in File > Build Profiles.
- The Play To Device window says that a device "has an app version that is not compatible". Install host version 3.4.1 through Previous Builds in TestFlight. If 3.4.1 is gone, install the version that TestFlight offers, and set the three PolySpatial versions in `Packages/manifest.json` and `PolySpatialVersion` in `Assets/MultiZone/Editor/MZPlatformChecks.cs` to it. Then run MultiZone > Check Play to Device Setup and the tests.
- The Console shows "SocketException: No route to host". Give Unity Hub, and Unity if it is listed, the Local Network permission, and restart both.
- The headset doesn't appear. Check that both devices are on a network that allows traffic between devices, or add a Direct Connection.
- The connection times out. Raise Connection Timeout (Seconds) in Advanced Settings from 2 to 5. If the macOS firewall is on, allow incoming connections for Unity.
- Play to Device worked once but doesn't connect again. Force quit the host app and open it again.
- Nothing appears on the headset. Look for errors in the Console, check the platform and the App Mode, and look around and down. If the windows are in an odd place, restart the host app and press Play again.
- The fist doesn't open the menu. Raise an open hand in front of you and close it within a second, with your thumb away from your index finger. While hands are tracked, the Console shows an `[MZ hands]` line every second with the shape the system reads for each hand. If no such line appears, check that the PolySpatial XR plug-in and Initialize XR on Startup are both on, on the Standalone tab of XR Plug-in Management.
- Holding the mouse button on empty space shows no ring. This happens once Play to Device has seen your hands in the current Play. Use the fist, or stop Play and press Play again with Connect on Play set to Disabled.
- PolySpatial stops working after a script change during Play. Stop Play, let Unity finish compiling, and press Play again.
- A scene is missing or looks wrong. Run MultiZone > Build Scenes.

Unity's PolySpatial FAQ at https://docs.unity3d.com/Packages/com.unity.polyspatial.visionos@3.4/manual/FAQ.html lists more fixes, including fixes for errors in Xcode builds.

## License and third party notices

MultiZone is released under the Apache License 2.0, in `LICENSE`. `NOTICE` credits DuoZone, which is also under the Apache License 2.0, for the ported class `MZDragPlane` and the project settings. `THIRD_PARTY_NOTICES.md` covers the third party material.

- The TextMesh Pro resources in `Assets/TextMesh Pro/` come under the Unity Companion License, and the LiberationSans font comes under the SIL Open Font License 1.1.
- The EmojiOne sprites need the credit in `Assets/TextMesh Pro/Sprites/EmojiOne Attribution.txt`.
- The two 360 degree photos, "Alps Field" by Andreas Mischok and "Lakeside" by Greg Zaal, come from Poly Haven under CC0, which places them in the public domain.
- The app screenshots and the generated sprites were made for MultiZone and come under its Apache License 2.0.
- The Unity packages aren't in the repository. Unity's Package Manager downloads them under Unity's own terms.
