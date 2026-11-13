# Table Top Scene: Design

> Status: design approved in conversation on 13 Nov 2026; this document is the written version. Earlier working name: "Shrink Down" / "Shrink In" (see `ProjectIdeas.md`, which is an older prototype idea, not the source of truth).
> Team: Garrett and Alan (both CSCI 4830, undergraduate; no graduate literature review needed).

## 1. Intent

A miniature world sits on a real table. Players around the table see it in **mixed reality** (color passthrough, hand tracking) as a tabletop diorama. Any player can **shrink into** the board and explore it from the inside in **full VR**, then **grow back out** whenever they like. Giants see tiny avatars moving through the streets; tiny players see enormous faces and hands overhead and the shadows those hands cast across the city.

**Why:** the course asks for a polished, multiuser, interesting VR/MR experience with a clear purpose (see `FinalProjectAssignment.md`). The purpose here is a **social tabletop game for a group in one room**: something fun that people would want to play together. What makes it worth experiencing is two scales of the same space at once, in the same room, around a real table, with players moving freely between them.

**What success looks like:** at the public demo (Tue 8 Dec 2026) a newcomer understands what to do within seconds, plays a round of hide and seek with strangers, shrinks in and grows out without getting sick or lost, and everything stays in sync. Graded 50% on purpose and experience, 20% technical quality (frame rate, stability, sync), 20% live demo, 10% website and video.

## 2. Goals, non-goals, anti-goals

**Goals**
- Two scales, one space: giants (MR) and tiny players (VR) see each other at the correct relative sizes, in sync.
- Free movement between scales, from any headset, at any time.
- A short, instantly understood game (hide and seek) built on that.
- The board feels like a real object on the table: anchored to the physical table, touched with bare hands (or controllers, for players who prefer them).
- Comfortable and stable: holds frame rate, no motion sickness for tiny players, no desync.

**Non-goals**
- Not educational, not a planning/architecture tool (that framing was considered and dropped).
- No remote (different-room) play. Everyone is co-located.
- No voice chat: everyone is in the same room and hears each other directly.
- No non-Quest client unless the spectator screen stretch goal is done.
- No large or procedurally generated worlds: one hand-built city board.

**Anti-goals (failure even if it technically works)**
- A tiny player gets motion sick or bumps into someone in the real room.
- Giants cannot find or see tiny avatars, or tiny players cannot tell where giants are: the scale gap must be readable both ways.
- The board drifts or sits visibly off the table, breaking the "real object" feeling.
- A newcomer needs a long explanation before playing.
- Features piled on at the expense of stability (technical quality and live demo are 40% of the grade).

## 3. Constraints

- **Hardware:** Meta Quest 3 / 3S. At least 4 headsets at the demo, more if needed.
- **Dates:** features lock **Tue 1 Dec 2026** (ad video due then too); demo **Tue 8 Dec, 12:00–3:00 pm**; final code **Thu 10 Dec, 11:59 pm**. Thanksgiving falls inside the build window.
- **Team:** two people. Rough capacity 20–25 hours per person per week.
- **Project:** Unity **6000.3.22f1**, URP 17.3, created from Unity's **MR template**: OpenXR 1.17.1, Meta OpenXR 2.5.1, AR Foundation 6.5, XR Hands 1.8.1, XR Interaction Toolkit 3.5.1. One sample scene so far. VelNet is not installed yet.
- **Networking:** VelNet (`edu.uga.engr.vel.velnet` from `https://vel-registry.invalid`, scope `edu.uga`). Relay with per-object ownership; network objects cannot be nested; RPCs are method indices, so all builds must match; networked prefabs must be in VelNetManager's Prefabs list. Android build needs Internet Access = Require.
- **AprilTag detection:** already proven working on Quest in the Lecture 8 lab. The team will choose a Unity AprilTag library at build time. (Unity's Meta OpenXR package does not expose passthrough pixels; camera frames come from Meta's Passthrough Camera API.)
- **Course rules:** every design decision must be justifiable by both team members; README must include members, purpose, how to run/join, links (website, video, APK release), design decisions, and AI usage with 3–5 real prompts. This repo is public: no course credentials in it.

## 4. Approaches considered

**A. One world, tiny player's rig scaled down (chosen).**
The board exists once, at real table size, in a shared board-relative coordinate frame. A tiny player's XR rig is uniformly scaled by `1/S` and placed on the board. Everything else follows automatically: giants' heads and hands are already "huge" to a shrunk player, and a shrunk player's avatar is already "tiny" to giants. Shrinking the rig also shrinks the virtual eye separation, which is what makes the world feel big.
- Pros: one copy of the content, one coordinate system, avatars need no special scaling, simplest networking.
- Cons: anything falling under gravity looks about √S ≈ 7× too fast to a tiny player; camera near clip and physics/character settings must be tuned for very small sizes.

**B. Two worlds: a full-scale world for tiny players, a miniature mirror for giants.**
Tiny players live in a 1:1 copy elsewhere in the scene; giants see a scaled copy; sync maps between them.
- Pros: physics looks correct to tiny players.
- Cons: two copies of every object, a mapping layer in all sync code, more places to desync. Rejected: the gameplay does not need falling physics, so the one advantage doesn't pay for the cost.

**Consequence of choosing A:** gameplay favors objects that are moved by hands (kinematic) over objects that fall, roll or topple.

## 5. Design decisions

### 5.1 Scale
- One config constant `S` (miniature ratio), target range **1:40–1:50**. Verify on a headset in week one, then lock.
- At 1:50 with a ~60 cm board: tiny avatar ≈ 3.4 cm tall to giants; board ≈ 30 m across to tiny players; a giant's hand ≈ 9.5 m long; giants' eyes ≈ 20+ m above the street.
- Below ~3 cm, avatars are hard for giants to see and pinch: that sets the upper bound on `S`.

### 5.2 Board alignment (co-location)
- A printed mat with **two AprilTags at opposite corners** of the board area.
- Board position = midpoint of the two tags; yaw = direction of the line between them; pitch and roll from gravity (table assumed level). More accurate than one tag's orientation.
- Detect over roughly 30 frames, average, then **lock** the board pose and turn the camera off (saves performance and stops jitter when hands cover the tags).
- A **re-align** action re-runs detection. A **manual fallback** (touch two marked corners with a fingertip, Lecture 9 two-point method) exists in case detection fails on the day.
- Each headset aligns itself to the same physical tags. No Meta shared spatial anchors.
- A headset must be aligned before its first shrink (so growing out returns to the right place).

### 5.3 Network model
- All shared poses are sent **in board-local coordinates** (`board.InverseTransformPoint` to send, `board.TransformPoint` to receive), so any aligned headset reconstructs the same scene.
- Each player owns their own avatar (Ownership Locked) and syncs: mode (Giant / Tiny / Transitioning), head pose, hand poses, and pinch state.
- Shared board objects (e.g. roofs) are scene network objects: grabbing takes ownership; non-owners are kinematic and apply updates.
- Game state (phase, timer, who is hiding/seeking/caught) lives on one network object owned by the master client. Events (catch, round start) go through RPCs to the owner.
- Late joiners get the current board and game state from the owner via VelNet's `IPackState` snapshot (secondary goal, see §6).

### 5.4 Giant mode (MR)
- Color passthrough, no visible virtual body for yourself.
- **Input: bare hands or controllers, switched freely.** Quest switches automatically when controllers are picked up or set down. Every giant action works with both: grab with a pinch (hands) or the grip button (controllers).
- Can grab and lift board pieces (roofs).
- Seen by tiny players as a large head and hands at true relative size. Giant hands are shown as hands whether they come from hand tracking or are driven by a held controller (how the controller-driven hand is posed is left to the builder).

### 5.5 Tiny mode (VR)
- Passthrough off, rig scaled by `1/S`, standing on the board.
- **Input: controllers only.** Hand tracking is not used in tiny mode.
- **Locomotion:** joystick smooth movement with a comfort vignette and snap turn. No teleport (it makes the tiny avatar pop around the board, which looks wrong to giants and breaks hide-and-seek).
- Real walking still works but is scaled by `1/S`, so a step barely moves you: players effectively stand still and use the joystick.
- Seen by giants as a small, brightly colored avatar with a ground ring.

### 5.6 Shrinking and growing
- **Shrink:** while still in passthrough, the player picks up their controllers (if not already holding them), grabs a small figure of themselves with the grip button and sets it down on the board. The view swoops in to that spot (the swoop animation itself is a secondary goal; a fade is the fallback). Shrinking requires controllers, so a player can never end up blind without a way to move or get out.
- **Grow:** the player holds a controller button (held, not tapped, so it can't fire by accident; which button is left to the builder) and returns to wherever their real body is standing, back in passthrough. No re-alignment needed. They can keep the controllers or set them down and use their hands.
- **Safety:** shrinking makes you blind next to other people. Players step back from the table before shrinking (onboarding prompt says so; a teammate acts as spotter at the demo).

### 5.7 The game: hide and seek
> ⚠️ **TEMPORARY / NOT FULLY DECIDED.** The rules below are the current direction. Exact rules, timings and role assignment will be settled during planning and playtesting.

- **Open play (default):** anyone at the table can shrink in or grow out whenever they like.
- **Hide phase (~20 s):** fog covers the board for giants; tiny players run and hide under roofs, in tunnels and arcades.
- **Seek phase (~90 s):** giants lean around the table, lift roofs, and **grab** a tiny player (pinch with a hand, or grip with a controller) to catch them. A caught player automatically grows out and joins the seekers.
- **Win:** if any hider is still free when the timer ends, the hiders win; otherwise the giants win.
- **Typical round:** 2 giants vs 2 tiny players (4 headsets).

**Round control (proposed defaults, Claude's call, also temporary):**
- Roles are not assigned: whoever is tiny when a round starts is a hider, whoever is a giant is a seeker.
- Any giant starts a round with a start button on the edge of the board. A round needs at least one hider and one seeker; otherwise the button is disabled.
- During a round, nobody can shrink in, since the giants have already seen the hiding spots. Hiders can grow out voluntarily (counts as caught). Caught players become seekers.
- When the round ends, everyone returns to open play. Rounds do not auto-repeat; at the demo a team member starts each round, so the pace fits who is waiting.
- If the master client leaves, VelNet hands the game-state object to the next master; an in-progress round is cancelled back to open play rather than resumed.

### 5.8 The board
- One miniature city, roughly 60 cm across, built from free low-poly assets (e.g. Kenney City Kit, CC0).
- Designed for hiding: plenty of cover, liftable roofs, tunnels, arcades; enough open street that tiny players can be seen when they move.

### 5.9 Performance
- Target a steady frame rate on Quest 3S (72 Hz minimum, 90 Hz preferred).
- Camera on only during alignment; low-poly assets; baked lighting where possible.

### 5.10 Development testing and demo staffing (Claude's call)
- Not every test needs a room full of headsets: keep a desktop/Editor client working (the MR template's XR Device Simulator plus a second Editor or build) so one person can check sync alone.
- Print two copies of the AprilTag mat so each team member can test at home, including over Thanksgiving.
- At the demo, visitors play; team members start rounds, spot tiny players, and explain design decisions, filling in as players only when there aren't enough visitors. Plan for up to 6 live headsets for network and frame-rate budgets.

## 6. Feature tiers

**Required**
1. VelNet session with synced head and hand avatars at both scales.
2. AprilTag board alignment plus manual re-align fallback.
3. Miniature city with hiding spots and liftable roofs.
4. Giant mode: passthrough; grabbing board pieces and roofs with bare hands or controllers, switched freely.
5. Tiny mode: controllers, scaled rig, joystick locomotion with comfort options, giant avatars visible.
6. Shrink (place your figure with a controller) and grow (hold a controller button) at any time from any headset.
7. Hide-and-seek loop: fog, timer, grab to catch, automatic grow-out, reset.
8. Stable frame rate; APK; README, website, video.

**Secondary goals**
- Shrink/grow swoop transition (passthrough fades out, view swoops into the board).
- Giant hand shadows sweeping over the city (warning cue and sense of scale).
- Readable tiny avatar: bright colors and ground ring.
- Late-joiner board state via `IPackState`.
- Several tiny players at once. *Hide and seek effectively needs this; treat as near-required.*
- *(Lower priority)* Giants carrying a tiny player, with comfort rules: the horizon stays level, vignette on while carried, set down gently.
- *(Lower priority)* 20-second onboarding prompts for each role.

**Stretch**
- Spectator screen showing a tiny player's view (strongly suggested for the public demo).
- Scaled sound: booming taps when giants touch the table, tiny footsteps.
- Real blocks with AprilTags that become giant buildings for tiny players.
- Pitch-shifted voices (deep giants, squeaky tiny players).
- A VelChat-powered tiny townsperson.
- Real objects on the table captured by the depth sensor appearing in the tiny world.
- Day/night cycle driven by a "sun" a giant moves.

**Demo preparation (not a feature)**
- Local VelNet server on a laptop with a travel router, so the demo does not depend on venue Wi-Fi.
- Rehearse on the actual devices and network.

## 7. Risks

| Risk | Mitigation |
|---|---|
| Scope: ~18 days to feature lock, including Thanksgiving | Full hide-and-seek loop playable by about **25 Nov** |
| Motion sickness for tiny players | Vignette, snap turn, slow walking speed, no forced camera rotation |
| Blind tiny players at a busy table | Step back before shrinking; spotter at the demo |
| Physics and clipping at tiny scale (approach A) | Tune near clip and character/physics settings in week one; avoid falling-physics gameplay |
| Giants can see everything from above | Lots of cover, roofs take effort to lift, fog during the hide phase |
| Tiny avatars hard to see or grab | Ground ring, bright colors, generous catch radius |
| Frame rate (passthrough + hands + shadows) | Camera only during alignment; low-poly; baked lighting |
| Demo-day network | Local server and router |
| Prior art (multi-scale MR/VR research, e.g. Piumsomboon et al. 2018; VR-giant games such as Davigo) | Be ready to explain what is different: one room, a real table, MR and VR together, free movement between scales |

## 8. Estimates

- **Time:** required ≈ 75–110 person-hours (AprilTag work is ≈ 6–10 h since detection already works); secondary goals ≈ +25–40 h. Fits required plus secondary by 1 Dec at 20–25 h per person per week; after 1 Dec, polish and bug fixes only.
- **Rubric (estimate):** about 82–92 total (purpose and experience 41–46, technical 15–18, demo 17–19, website and video 9–10). Originality about 8/10 within the class.

## 9. Left to the builder

- Exact value of `S` within 1:40–1:50 after on-headset testing.
- Code structure, class names, scene layout, which XRI components to reuse from the MR template.
- How avatars are rendered (hand mesh vs simplified hands) and how hand poses are compressed for the network, as long as giant hands read clearly to tiny players and cast usable shadows.
- Network send rates and smoothing method.
- Tiny-mode movement speed, vignette strength, snap-turn angle (within comfort guidance above).
- Roof behavior after release (e.g. spring back into place vs stay where dropped).
- City layout and asset choice, within §5.8.
- How the fog is rendered for giants during the hide phase.
- Which controller button grows you out, and how long it must be held.
- Which Unity AprilTag library to use, the tag family, and the printed tag size (chosen by the team at build time).
