# Hide and Shrink

**Team GarrettAlan** · UGA CSCI 4830 Virtual Reality, Fall 2026 · Meta Quest 3 / 3S

**Website:** https://ugavrclass2026.github.io/final-project-GarrettAlan/  
**Video:** [teaser on the website](https://ugavrclass2026.github.io/final-project-GarrettAlan/#video) (34 s; the file is also in [`docs/video/`](docs/video/))  
**Release:** [latest release](https://github.com/ugavrclass2026/final-project-GarrettAlan/releases/latest): `HideAndShrink.apk` for Quest 3 / 3S and `HideAndShrinkSpectator_Windows.zip` for a Windows PC (the spectator screen)

[![Watch the teaser (34 s)](docs/video/table-top-teaser.jpg)](https://ugavrclass2026.github.io/final-project-GarrettAlan/#video)

*Click the picture to watch the teaser on our website.*

## Team

- **Garrett**: networking and alignment. The shared VelNet session and avatars, the giant's mannequin body with tracked fingers, AprilTag alignment from the passthrough camera, hand and controller interaction with Meta's Interaction SDK, the generated city (towers, stairs, bridges, balconies) and the table, the hand cutaway, launch and teleport pads, tiny-player movement, and the spectator screen.
- **Alan**: tiny mode and the game. Shrinking into the city and growing out, the manual alignment fallback, and the hide-and-seek game: catching by grabbing, the start countdown and mode lock, the 2-minute timer and win/lose screens, pings, power-ups, the "giant is near" vignette, sound, and the hiders' rules panel. Also the first graybox city with liftable roofs, the website and the teaser video.

## Purpose

*Hide and Shrink* is hide and seek across two scales, for a group of friends in one room, gathered around a table the way they would sit down for a board game.

A miniature city (1.25 × 0.85 m) sits on a real table, anchored to it so every headset sees it in the same spot. One player stays full size as **the giant**: they see the city on the table in mixed reality, walk around it and reach into it with their bare hands or controllers. Everyone else points at a street and **shrinks into it**, 45 times smaller, and hides at human size in VR: in towers, on balconies, across bridges, on rooftops. The giant has two minutes to catch every hider by grabbing them; the hiders run, use power-ups and pads, and win if anyone is still free at the end.

What makes it worth trying is that both scales share one space at the same time: the hiders look up at an enormous figure leaning over the rooftops, and the giant sees tiny figures running through the streets on a table in their own room.

## How to run

**Devices:** Meta Quest 3 or 3S headsets, one per player, with Touch controllers (the giant can also use bare hands). Every headset needs internet access (the session runs on a VelNet relay server; the release builds use the lab's server). Optional: a Windows PC with a monitor or projector for the spectator screen.

**Install**
- **Quest:** download `HideAndShrink.apk` from the [release](https://github.com/ugavrclass2026/final-project-GarrettAlan/releases/latest) and sideload it (Meta Quest Developer Hub, SideQuest or `adb install HideAndShrink.apk`). The app shows up as *Hide And Shrink* under *Unknown Sources*.
- **Spectator (optional):** unzip `HideAndShrinkSpectator_Windows.zip` on a Windows PC and run `HideAndShrinkSpectator.exe`.

Every headset and the spectator must run the same release: builds from different commits can't see each other.

**Set up the table**
1. Print the two AprilTags (family **tagStandard41h12**, IDs **0** and **1**) **18 cm across**, so the inner white square is 10 cm.
2. Put them on opposite corners of a square mat in the middle of a table at least 1.25 × 0.85 m. The city is centered on the mat and overhangs it.

**Join**
1. Start the app on every headset in the same room. The first time, allow the camera permission: the app needs it to find the tags.
2. Each headset joins the shared session automatically. Look at the two tags: the city appears on the table.
3. If the camera can't find the tags, a help panel opens after 15 s (press **Y** to open it any time): hold the left **Menu** button for 2 s, then touch the center of tag A and then tag B with the tip of the right controller, pulling the trigger at each.
4. The spectator screen joins the same session on its own and shows the city from above, with a circle over every hider. **F11** switches fullscreen/window, **Escape** quits.

**Play**
- **Pick one giant.** Everyone else steps back from the table (you can't see the room while tiny) and shrinks in: pick up your controllers, hold **A**, point at a street (the laser turns green) and let go.
- **Hiders (tiny):** left stick to walk, right stick to turn (Meta's standard controls, including jumping). Step into the colored center of a pad: green **launch pads** fly you across the city, yellow **teleport pads** send you to another one, pink and blue **power-ups** make you invisible or immune for 15 s. Hold **B** to grow back out (between games). A rules panel shows while you wait for a game.
- **Giant (full size):** hold **X** for 1.5 s to start a game. After a 10 s countdown you have 2 minutes to catch every hider: close your hand on one (pinch or fist, or squeeze the grip with a controller) when they flash white. Bring a hand close to a building to see inside. Pings show where hiders were at 0:30, 0:20 and 0:10 left.
- **During a game** everyone is locked into their role; a caught hider grows out and joins the seekers. A hider who needs to leave can always hold **B** for 5 s. Everyone gets a win or lose screen with the game's stats.

**Build from source:** Unity **6000.3.22f1** with Android build support, and git (Unity downloads [VelNet](https://github.com/velaboratory/VelNetUnity) from GitHub). You need a VelNet server: run your own (`docker run -p 5000:5000 -p 5000:5000/udp velaboratory/velnet`, see the [VelNet server](https://github.com/velaboratory/VelNetServerRust)) and put its address in a new file `Assets/FinalProject/Resources/VelNetServer.txt` as one line `host:port` (the file is git-ignored; without it the app can't connect). Open the project, use the Android build profile (Quest), and build `Assets/Scenes/FinalProject.unity`. The spectator is built with menu **Final Project > Build Spectator (Windows)**. More detail for developers is in [`CLAUDE.md`](CLAUDE.md) and the plans in [`AgentReference/`](AgentReference/).

## Design decisions

The full reasoning, with every revision, is in [`AgentReference/TableTopDesignPlan.md`](AgentReference/TableTopDesignPlan.md). The main choices:

- **MR for the giant, VR for the hiders.** The giant has to see the real table, the room and the other people around it, so they stay in passthrough. A hider is inside a city 45 times bigger than the table; passthrough would only show a room that makes no sense at that scale, so tiny mode is full VR, with a virtual table under the city so it doesn't float in the dark.
- **One city, one coordinate frame.** Everything shared is sent relative to the board, not the room. Shrinking doesn't shrink the player: the tiny player's headset scales its own copy of the city up 45× around them. Physics, the character controller and the camera near plane all keep working at human size, and the giant automatically sees the hider as a 4 cm figure. (We first planned to shrink the player's rig instead, but the table anchor lives under the rig, and the near plane would have clipped the street.)
- **Two AprilTags instead of shared spatial anchors.** Each headset finds the same two printed tags with its passthrough camera and puts the city at their midpoint, turned along the line between them. Two points far apart give a better heading than one tag's own orientation, nothing depends on a vendor cloud or team accounts, and a manual two-point fallback with the controller works if the camera fails. The camera runs only while aligning, to save frame rate.
- **Quest 3 / 3S with Meta's Interaction SDK.** We started on Unity's XR Interaction Toolkit and switched on feature-lock day: Meta's hand grabbing (pinch and palm grabs, hands that wrap around objects) was clearly better for bare hands, which is how a giant reaches into a city. Bare hands interact by touch only (no rays), so the city feels like a real object and nobody grabs across the table by accident.
- **Controllers for hiders, smooth movement with comfort settings.** Tiny players move with the stick, snap turn and a vignette, never free teleport (a hider popping around the board looks wrong to the giant). Fixed launch and teleport pads are the exception: everyone can see them, so a vanishing hider is part of the game, not a glitch.
- **How people see each other.** Hiders appear to the giant as small figures in one of six bright colors with a visor that shows where they look. The giant appears to hiders as a faceless mannequin in their color, posed from the head and hands, with fingers that follow the real ones: a floating head and hands looked like a ghost from street level, and a faceless figure doesn't invent a face we don't track. Giants see each other directly in passthrough.
- **Catching by grabbing.** Closing your hand on a hider is the most natural thing for a giant to do and needs no teaching. Only closing counts (a fist can't rake the streets), hiders flash white when they're in reach, and a hand near a building cuts a round hole in it so the giant can see what they're reaching for.
- **One giant, short rounds, a mode lock.** One seeker makes the roles obvious to a newcomer. A 10 s countdown gives hiders a head start, a 2-minute limit gives hiders a way to win and keeps the demo queue moving, and locking everyone's mode stops a hider from escaping a hand by growing out (except a slow 5 s emergency exit, because a hider is blind to the real room).
- **Networking: VelNet.** The lab's relay with per-object ownership: each player owns their avatar; the game and power-ups are scene objects owned by the master client. Poses go in board space, about 108 bytes per player per update. The spectator screen is a Windows build of the same scene that only listens, so it adds no traffic.
- **Look and sound.** The city, the mannequin and the table are generated by Python scripts in headless Blender ([`ArtSource/`](ArtSource/)), so they can be regenerated after a change and are free to publish (the mannequin is CC0 from MakeHuman). Open window holes instead of glass let both sides see in and out without transparency costs on Quest. Sound marks the moments that matter (countdown, pings, near misses, catches, power-ups) so onlookers can follow too; the giant hears it quieter because they're in a real, noisy room.
- **Left out:** liftable roofs (built twice, then replaced by the hand cutaway), voice chat (everyone is in one room), remote play, the swoop transition, carrying hiders, hand shadows and music. We chose a stable, in-sync game over more features.

## AI usage

We both worked with AI coding agents throughout, on separate machines. Because the two agents never see each other's chats, the repo itself was how they stayed in sync: [`CLAUDE.md`](CLAUDE.md) and [`AGENTS.md`](AGENTS.md) carry the same rules for both agents, and every change had to update the design plan or the implementation plan ([`AgentReference/`](AgentReference/)) in the same commit, with a progress log at the bottom.

### Garrett

- **Tools and models:** Claude Code (in the Claude desktop app) with **Claude Opus 5.5**, plus headless Blender driven by the generated Python scripts.
- **How much:** about 250 prompts over 25 sessions between 10 Nov and 10 Dec. The usual loop was: describe the feature, ask the agent to say how hard it is or show a mockup before building, approve a plan, then test in the Editor or on a headset and report back.
- **What it got right quickly:** the scene builder that generates the whole scene, and the EditMode tests, the VelNet session and networked avatars (working on two headsets the same day), the generated city from one long prompt (plus one re-layout after the first, slanted roads looked bad), the mannequin through MakeHuman's Blender plugin instead of an unlicensed download, launch and teleport pads from a short spec, and the spectator screen in an afternoon on demo day.
- **What took many tries:**
  - AprilTag alignment that worked for a few seconds and then never again. It took a day of logging (down to `adb shell dumpsys media.camera`) to find that Meta OpenXR's camera images stall after a few seconds; switching to Meta's Passthrough Camera Access fixed it.
  - Hand interaction: rays kept coming back on bare hands, and controllers were invisible; we went from XR Interaction Toolkit to Meta's Interaction SDK to Meta's own camera rig in one day.
  - Builds that couldn't see each other: VelNet renumbers some scene object ids after a script reload, and RPCs are sent by index, so every headset had to be built from the same commit.
  - Tiny movement: climbing stairs felt like jumping onto every step (solved with invisible ramps), and players stuck to walls (the step height was larger than the capsule radius).
  - The hand cutaway's size and position took several headset rounds (7, then 14, then 10 cm; the hole sat beside the controller until it used the controller's own position).
- **Real prompts** (some trimmed, marked […]):
  1. *(18 Nov)* "I want to start making the main scene. Make a new scene called FinalProject that has basic passthrough. For now, I want april tag detection, use the installed april tag package to create the world anchor for the mr scene. The anchor and scene setup should be the main focus, build it with the entire project in mind. As a temporary debug thing, render a wireframe cube at the two april tags used, and render a ray from one to the other that reflects the world anchor / origin. Let me know if this doesn't make sense."
  2. *(2 Dec)* "I want to make a model for the giant that shows in tiny mode. For now I want it to be a blank solid color mannequin model, with a blank face. Look for a free model online, and if there is not a good one then say how hard it would be to make in blender"
  3. *(3 Dec)* "I want to generate the city map for the game. Generate it in blender and add textures where needed. The dimensions for the map are 1.25 meters long by 0.85 meters wide. The skyscraper buildings should range from 0.3 to 0.6 meters tall, with some lower buildings near the ground, but mostly skyscrapers. […] The buildings should have windows so that you can see into and out of them, and should have stairs inside for the tiny people to climb up the floors. Some buildings should have holes in the sides and small bridges connecting them […] When building all of this, make sure that the scale is kept consistent for the tiny to large scale."
  4. *(7 Dec)* "I want to make it easier for the giants to see inside buildings. Is it possible to make some sort of shader or other solution that turns a small area of the building around a giant's hand transparent when they bring their hand close? I'm imagining where the giant moves their hand closer to a wall, and a circular area of the wall slowly fades away until the giant's hand is all the way inside. I would want this area to be configurable so that I can make it smaller or larger. […] Don't make anything yet but tell me if this is possible and how hard it would be."
  5. *(7 Dec)* "Launch Pad: A small gray disk on the ground with 2cm diameter. It should have a green symbol floating above it that is a double arrow (>> but up), along with green particles that travel upward for 2cm and fade away near the end. […] When the player gets launched, their movement should be disabled and the comfort vignette should appear. […] Give me a preview of the colors and icons before starting"

### Alan

- **Tools and models:** Claude in the Claude desktop app (Claude Opus 5.5), with the repo folder connected so it could read and edit the project, run git and Python, and check the scene file before each commit. Claude's design canvas for the power-up mockups.
- **How much:** roughly 180 prompts over 6 chats between 17 Nov and 9 Dec, most of them in two long chats: shrinking, tiny mode and the website (2–3 Dec), and the hide-and-seek game (7–9 Dec). Many were short follow-ups: a screenshot of the Editor, a Console error, or "I'm ready to commit and push". The usual loop was: describe the feature in a few sentences, read the agent's plan (where we hadn't decided a rule, it proposed one and marked it as a proposal), let it write the code and update both plans, then compile, rebuild the scene, test in the Editor or on the headset and report back.
- **What it got right quickly:**
  - Game features from a short description: catching by grabbing (including the rule that you can't grab through a wall), the start countdown and mode lock, "last seen" pings, the 2-minute timer with the win/lose screen and stats (plus 9 tests for who wins), and the power-ups.
  - Mockups before building: three looks for the power-up coins on a design canvas; we picked the crystal tokens and it built those.
  - Staying in step with Garrett: every change updated the design and implementation plans, and before each commit it checked that the scene had been rebuilt and listed the files to add.
  - Everyday help: reading the plans to me, finishing a stuck merge, `adb` commands for headset logs, and the website and README.
- **What took many tries:**
  - Shrinking: the 4.5 cm figure couldn't be grabbed with the controller grip on the headset, so we switched to point-and-shrink (hold A, aim a laser at a street, let go). In the Editor the tiny player kept falling through the street until the collision layers were fixed, which took several rounds of screenshots and Inspector values.
  - The agent can't run Unity, so its code was only syntax-checked until I compiled and tested it. Some problems only showed up on the headset: the X and Y buttons needed a fix to Meta's OVRInput mapping, and grabbing a hider had to be made easier.
  - Working in parallel: my first catching code was built on an uncommitted city of mine and had to be redone on Garrett's city after a pull, and task numbers in the plans shifted when we both claimed tasks on the same day.
  - Feel: the dark-edges "giant is near" effect alone didn't feel scary enough, so it got a heartbeat pulse and controller thumps; a heartbeat sound was added and removed the same evening, and the looping power-up sounds became one chime at pickup and one when the power runs out.
- **Real prompts** (as typed):
  1. *(2 Dec)* "i am not able to grab it, can you switch where we can point where we want to shrink and then press a button to shrink"
  2. *(7 Dec)* "Hello, my partnher and I have started on the basis of the game he is working on imporving the map and I want to working on the actual game its self. It is a hide seek where a giant can watch the city and players have to hide and not get caught. The first thing i want to implemant is the giant being able to grab a small person to catch it"
  3. *(7 Dec)* "This is good we are heading on the right direction. Can we switch the time between pings to 10 seconds. We want start a 2 min timer for the hunter. Will there be stats at the end of the game? We want to have a loser and winner screen."
  4. *(7 Dec)* "We came up with ideas on how to make our game better. We thought of having powers laying around the map. We were thinking of adding a invisablity power and being immune power from giants grab. Both are four 15 seconds. We were thinking of it being like floating coin with the symbols. The invisbleity can be like eyes and the immune power be a shield. Can you make mocks up of the coins we want it be cool and different colors. We will place these coins in the map ourselves but we do want the spot to be the same but the coin be randomize in that spot"
  5. *(7 Dec)* "We like to add when a giant is near the screen gets darker in the edges, something similar to hello neighbor when the neighbor is near. Basically the field of view shrinks. This happens when the giant is 15cm away."

## Repository

- [`Assets/FinalProject/`](Assets/FinalProject/): all project code (`Scripts/`), editor builders (`Editor/`), EditMode tests (`Tests/EditMode/`), models, prefabs and settings. The main scene `Assets/Scenes/FinalProject.unity` is generated by **Final Project > Rebuild FinalProject Scene**.
- [`ArtSource/`](ArtSource/): headless-Blender scripts that generate the city, the mannequin and the table.
- [`AgentReference/`](AgentReference/): the assignment, the design plan, the implementation plan with its progress log, and the lab's VelChat reference.
- [`docs/`](docs/): the website (published with GitHub Pages) and the teaser video's source.

**Third-party:** [VelNet](https://github.com/velaboratory/VelNetUnity) (UGA VEL), [jp.keijiro.apriltag](https://github.com/keijiro/AprilTag) (Keijiro Takahashi), Meta XR Core SDK, Interaction SDK and MR Utility Kit, Unity OpenXR, AR Foundation and XR Hands. The mannequin is made with [MakeHuman / MPFB 2](https://github.com/makehumancommunity/mpfb2) (CC0 output). Sound effects are generated in code.

## Website

The website's files are in [`docs/`](docs/) (`index.html`, with the teaser video in `video/` and the photos in `images/`). GitHub Pages publishes that folder from this repo (*Deploy from a branch: main, /docs*) at https://ugavrclass2026.github.io/final-project-GarrettAlan/, so pushing a change to `docs/` on `main` updates the site within a minute or two. The first version of the site was published from Alan's repo [alan-acosta1/Hide-and-Shrink](https://github.com/alan-acosta1/Hide-and-Shrink) while this repo was private.
