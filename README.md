# MultiZone

Mixed reality (MR) turns the space around a person into a workspace, where people place many application windows around their body and rely on where each window sits. When remote collaborators share windows in MR, today's tools decide on the sender's side where a shared window appears, so it lands on top of the receiver's own windows, and every receiver has to move it and rearrange their layout. MultiZone is a multi-user MR workspace built on receiver-centered sharing. The sender decides what to share and with whom, and each receiver's own layout decides where it lands. Shared windows enter zones in each receiver's layout, and an AI agent suggests where each shared zone goes and privately tells each person when their private work conflicts with what the team has shared.

This repository holds the MultiZone prototype for Apple Vision Pro, built with Unity and PolySpatial. It runs in the Unity Editor with a mouse, or on the headset through PolySpatial Play to Device.

## What you need

- A Mac with Apple silicon.
- Unity 6000.3.19f1 with the visionOS Build Support module, installed through Unity Hub.
- A Unity license with Pro Editor access, which PolySpatial requires. Unity Pro works, and so do the free Unity Student and Unity Educator plans. Unity Personal does not work.
- To run it on the headset, an Apple Vision Pro on the same Wi-Fi network as the Mac.

## Setup

1. Clone this repository and open the folder in Unity Hub with Unity 6000.3.19f1. The first import downloads the packages, including PolySpatial 3.4.1, and takes a few minutes.
2. In File > Build Profiles, select visionOS and click Switch Platform.
3. Open `Assets/MultiZone/Scenes/MultiZone Part 1.unity` and press Play. The scene runs in the Game view, and you use it with the mouse.

## Running on Apple Vision Pro with Play to Device

Play to Device runs the app in the Unity Editor and shows it on the headset, so you need neither Xcode nor a build.

1. On the headset, install TestFlight from the App Store. Then open https://testflight.apple.com/join/15PwZO6I and install Unity Play to Device Host. Its version must be 3.4.1, the same as PolySpatial. If TestFlight offers another version, install 3.4.1 under Previous Builds.
2. Put the Mac and the headset on the same Wi-Fi network, and open the host app on the headset.
3. In Unity, open Window > Play To Device > Play To Device, and tick Connect next to your headset. If the headset is not listed, add it under Advanced Settings with its IP address and port 9876.
4. Set Connect on Play to Enabled and press Play. The scene appears on the headset.

If the headset never shows up, allow Unity Hub and Unity under System Settings > Privacy & Security > Local Network on the Mac, and make sure the Wi-Fi network lets devices reach each other. Campus networks often block this, and a home router or a phone hotspot usually works.

## Using the system

The project has two scenes in `Assets/MultiZone/Scenes/`, and in both you are Alice.

- Part 1 is the system on its own. You make zones, open apps as windows, and share zones with your teammates Bob and Carol.
- Part 2 adds a short story. Bob and Carol share zones with you, and the AI agent suggests where each one goes.

The controls are as follows.

- To open the menu on the headset, open your hand and then make a fist. In the Editor, hold the left mouse button on empty space until the ring fills.
- In the menu, "New zone" makes a zone from one of six layouts, "Open app" opens an app as a window, and "Space" changes the place around you.
- To move a window, pinch it on the headset or drag it with the mouse. Drop it into a zone cell to share it with the zone's members, or drop it outside a zone to keep it private.
- To choose who sees a zone or to change its layout, pinch "..." on the zone's title bar.
- In Part 2, answer the agent with "Put it there", "I'll place it", or "Not now".

## Code structure

All of MultiZone's code is in `Assets/MultiZone/`. The rest of the project is standard Unity setup.

| Folder | What it holds |
| --- | --- |
| `Runtime/Space/` | The spatial system that both scenes run. `MZSpaceWorld` is the root of each scene and builds everything else. `MZSpaceMenu` is the menu, which `MZSpaceHands` opens with the fist gesture and `MZSpaceAir` opens with the mouse. `MZSpaceZone` and `MZSpaceWindow` draw zones and windows, `MZSpaceAgent` draws the agent, `MZSpaceStory` runs the story of Part 2, and `MZSpaceEnvironment` shows the places in the Space menu. |
| `Runtime/Model/` | The data and rules in plain C#. `MZTeamState` holds the people, windows, and zones and decides who can see and move what. `MZMediator` holds the agent's rules, and `MZSimpleScenario` defines the people, the apps, and the starting state of each scene. |
| `Runtime/View/` | Shared interface code, including `MZDragPlane`, which turns a mouse drag or a pinch into a position in the room and is ported from DuoZone. |
| `Editor/` | Editor tools. `MZSceneBuilder` builds both scenes from code (MultiZone > Build Scenes). |
| `Scenes/`, `Resources/` | The two scenes, and the app screenshots and 360 degree photos that the windows and places show. |
| `Tests/` | EditMode and PlayMode tests. |

When a scene loads, `MZSpaceWorld` creates an `MZTeamState` and builds the views. Every change, such as dropping a window into a zone, goes through `MZTeamState`, which checks the rules and reports the change, and `MZSpaceWorld` then redraws what the current person may see.
