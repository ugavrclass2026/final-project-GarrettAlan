# Table Top Scene: Design

> Status: design approved in conversation on 13 Nov 2026; this document is the written version. Revised 18 Nov 2026: tiny mode now scales the board up instead of shrinking the rig (§4, §5.5), and the experience on top of the platform is left open (§5.7). Revised 19 Nov 2026: board layout and orientation as built (§5.2, §5.8); avatar look and synced hand state (§5.3). Revised 28 Nov 2026: AprilTag tag-size definition corrected (§3); bare hands interact by touch only, no rays (§5.4); XRI hand mesh shown on your own bare hands (box mittens tried and dropped 29 Nov), controller models hidden (§5.4). Revised 1 Dec 2026 (Alan): manual alignment fallback uses the right controller + trigger with a dot marking the measured point, not a fingertip (§5.2). Implementation plan: `TableTopImplementationPlan.md`. Earlier working name: "Shrink Down" / "Shrink In" (see `ProjectIdeas.md`, which is an older prototype idea, not the source of truth). Revised 1 Dec 2026: interaction switched from XRI to Meta Interaction SDK for hands and controllers, on Meta's OVR camera rig with Unity passthrough only (§5.4). Revised 1 Dec 2026 (docs review): testing setup without the XR Device Simulator (§5.10), XRI mentions updated (§4, §9). Revised 2 Dec 2026: shrinking is point-and-shrink (hold A, point at a street, let go) instead of grabbing a figure (§5.6). Revised 2 Dec 2026: giants seen by tiny players are a posed faceless mannequin (§5.4). Revised 3 Dec 2026: one giant, everyone else tiny (§5.7). Revised 3 Dec 2026: the giant mannequin's fingers follow the real fingers (§5.3, §5.4), and its arms stretch to keep the hand on the real hand (§5.4). Revised 3 Dec 2026: AprilTag camera images come from Meta Passthrough Camera Access instead of Meta OpenXR's Camera Image Support (§3, §5.4). Revised 3 Dec 2026 (Garrett): new city map model, 1.25 × 0.85 m with 20 towers (§5.8). Revised 3 Dec 2026 (Garrett): the city is on the board, replacing the graybox and its liftable roofs; the square tag mat stays and the board overhangs it (§5.2, §5.8). Revised 7 Dec 2026 (Garrett): tiny players slide up tower stairs on an invisible ramp instead of stepping, and tower roofs are flat with the stairwell open onto them (no stair hut) (§5.8). Revised 7 Dec 2026 (Garrett): some tower floors have no windows (§5.8). Revised 7 Dec 2026 (Garrett): wooden balconies are generated for every tower, ready to hang on any floor (§5.8). Revised 7 Dec 2026 (Garrett): 19 balconies on 16 towers are on the board (§5.8). Revised 7 Dec 2026 (Garrett): the wall beside the roof stair opening matches the parapet (§5.8). Revised 7 Dec 2026 (Alan): giants catch tiny players by grabbing them (§5.7). Revised 7 Dec 2026 (Alan, later): starting a game locks everyone into their mode (§5.7). Revised 7 Dec 2026 (Alan, later): "last seen" pings for the giant (§5.7). Revised 7 Dec 2026 (Alan): easier grabbing, grabs reach through buildings, and a 10 s start countdown with hiders invisible (§5.7). Revised 7 Dec 2026 (Garrett): tiny players move at 5 m/s, jump higher and can steer in the air (§5.5). Revised 7 Dec 2026 (Garrett, later): hand cutaway, giants see into towers around their hands (§5.8).
> Team: Garrett and Alan (both CSCI 4830, undergraduate; no graduate literature review needed).

## 1. Intent

A miniature world sits on a real table. Players around the table see it in **mixed reality** (color passthrough, hand tracking) as a tabletop diorama. Any player can **shrink into** the board and explore it from the inside in **full VR**, then **grow back out** whenever they like. Giants see tiny avatars moving through the streets; tiny players see enormous faces and hands overhead and the shadows those hands cast across the city.

**Why:** the course asks for a polished, multiuser, interesting VR/MR experience with a clear purpose (see `FinalProjectAssignment.md`). The purpose here is a **social tabletop game for a group in one room**: something fun that people would want to play together. What makes it worth experiencing is two scales of the same space at once, in the same room, around a real table, with players moving freely between them.

**What success looks like:** at the public demo (Tue 8 Dec 2026) a newcomer understands what to do within seconds, plays with strangers (the exact experience is still open, see §5.7), shrinks in and grows out without getting sick or lost, and everything stays in sync. Graded 50% on purpose and experience, 20% technical quality (frame rate, stability, sync), 20% live demo, 10% website and video.

## 2. Goals, non-goals, anti-goals

**Goals**
- Two scales, one space: giants (MR) and tiny players (VR) see each other at the correct relative sizes, in sync.
- Free movement between scales, from any headset, at any time.
- A short, instantly understood experience built on that (not decided yet; hide and seek is the leading candidate, see §5.7).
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
- **Project:** Unity **6000.3.22f1**, URP 17.3, created from Unity's **MR template**: OpenXR 1.17.1, Meta OpenXR 2.5.1, AR Foundation 6.5, XR Hands 1.8.1; interaction by Meta Interaction SDK 209 with Meta XR Core SDK (since 1 Dec; XR Interaction Toolkit and the template's own assets were removed the same day). Main scene `Assets/Scenes/FinalProject.unity`, generated by `FinalProjectSceneBuilder` (see `CLAUDE.md`).
- **Networking:** VelNet (`edu.uga.engr.vel.velnet` from `https://vel-registry.invalid`, scope `edu.uga`). Relay with per-object ownership; network objects cannot be nested; RPCs are method indices, so all builds must match; networked prefabs must be in VelNetManager's Prefabs list. Android build needs Internet Access = Require.
- **AprilTag detection:** built and working: Keijiro `jp.keijiro.apriltag`, family tagStandard41h12, tag IDs 0 and 1, 0.10 m tag size (AprilTag measures 41h12 at the inner white square where the black ring meets it, 5 of the 9 cells, so each printed tag is 18 cm across), using camera images from Meta's Passthrough Camera Access (MR Utility Kit, since 3 Dec 2026; headset builds only). Why the change: Meta OpenXR's Camera Image Support (used until then) stops delivering new images a few seconds after it starts and only recovers ~30 s later, so the tags were found only if both were seen in the first seconds; Passthrough Camera Access is Meta's own maintained camera path and also gives the camera pose at the moment each image was taken.
- **Course rules:** every design decision must be justifiable by both team members; README must include members, purpose, how to run/join, links (website, video, APK release), design decisions, and AI usage with 3–5 real prompts. This repo is public: no course credentials in it.

## 4. Approaches considered

**A. One world, one board frame (chosen).**
The board exists once, at real table size, in a shared board-relative coordinate frame, and everything shared is sent in that frame. Tiny mode is a change to how one headset *views* that frame: the tiny player's headset scales its own copy of the board up by `S` around them, so a chosen street lands under their real feet at human size. The XR rig itself never changes scale. Because poses are sent relative to the board, everyone else sees the same thing as if the player had shrunk: a tiny player's head arrives `S` times closer to the board, so giants see a ~4 cm figure, and giants' heads and hands, drawn through the scaled-up board, look `S` times bigger to the tiny player.
- Pros: one copy of the content, one coordinate system, simplest networking. Physics, the character controller and the camera all run at normal human sizes, so gravity looks right to the tiny player and nothing near the camera clips.
- Cons: objects simulated by a giant (at table scale) still fall about √S ≈ 7× too fast as seen by a tiny player.

*Revised 18 Nov 2026.* The first version of this approach shrank the tiny player's **rig** by `1/S` instead. It was changed before implementation because in this project:
1. The spatial anchor that pins the board to the table is an AR trackable *under the XR Origin*, so shrinking or moving the rig would drag the board with it.
2. The camera's 1 cm near clip would act like ~45 cm at tiny scale and clip the street in front of the player.
3. Physics and the character controller would have to work at 4 cm sizes.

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
- The tags sit on opposite corners of a **square** mat, so the line between them is the mat's diagonal; the board is turned −45° from that line so its edges run along the mat's edges (tag A at one corner, tag B at the opposite one). A rectangular mat would need a different angle.
- **The 1.25 × 0.85 m city board (since 3 Dec) is centered on that square mat and overhangs it**, long side along the mat's edge that runs from tag A's corner toward tag B's side (anchor +X). Why: the printed mats, the −45° offset and the Editor's simulated tags all keep working, and nobody has to print a 1.25 m mat; the only cost is that the table must be at least 1.25 × 0.85 m with the mat in the middle. The board covers the tags once aligned; re-aligning still works because the camera reads the real image.
- Detect over roughly 30 frames, average, then **lock** the board pose and turn the camera off (saves performance and stops jitter when hands cover the tags).
- A **re-align** action re-runs detection. A **manual fallback** (Lecture 9 two-point method) exists in case detection fails on the day: hold the left menu button 2 s, then touch the center of tag A and then tag B with the right controller, pulling the trigger at each. A small dot marks the exact point being measured. A controller rather than a fingertip, because the trigger confirms without moving the tip, while a pinch would pull the finger off the point being measured. It uses the same math and yaw offset as camera alignment, so both put the board in the same place. (Revised 1 Dec 2026.) If the camera hasn't found the tags after 15 seconds, a help panel in front of the player explains these steps (also opened any time with Y on the left controller); holding the menu button again redoes a manual alignment that landed in the wrong place. (Added 2 Dec 2026.)
- Each headset aligns itself to the same physical tags. No Meta shared spatial anchors.
- A headset must be aligned before its first shrink (so growing out returns to the right place).

### 5.3 Network model
- All shared poses are sent **in board-local coordinates** (`board.InverseTransformPoint` to send, `board.TransformPoint` to receive), so any aligned headset reconstructs the same scene.
- Each player owns their own avatar (Ownership Locked) and syncs: mode (Giant / Tiny / Transitioning), head pose, hand poses, whether each hand is tracked, pinch/grip state, and how far each finger is curled (for the giant mannequin's fingers, §5.4).
- **Avatar look (as built 19 Nov 2026, graybox until the art pass):** a head sphere with a dark visor on the front, so everyone can see where a player is looking, and two mitten hands that close when the player grips or pinches. Tiny players also get a body hanging below the head, because to giants they need to read as little people standing in the street; giants get no body, since other giants see their real bodies in passthrough and to tiny players a giant is a looming head and hands (§1). Each player has one of six bright colors (picked from their network id) so players are easy to tell apart and tiny ones stand out against the gray city. A hand that loses tracking (or a controller put down) is hidden instead of freezing in mid-air.
- Shared board objects (e.g. roofs) are scene network objects: grabbing takes ownership; non-owners are kinematic and apply updates. If two players grab the same roof at the same instant, the lower network id keeps it and the other hand lets go (VelNet never echoes a client's own ownership message, so without a tie-break both could end up thinking the other owns it and the roof would hang in mid-air). The owner leaving hands the roof to the master client, which glides it home. (Added 2 Dec 2026.)
- Whatever experience is chosen (§5.7) keeps its state on one network object owned by the master client, with events sent to the owner as RPCs.
- Late joiners get the current board state from the owner via VelNet's `IPackState` snapshot (secondary goal, see §6).

### 5.4 Giant mode (MR)
- Color passthrough. No virtual body for yourself, with one exception: **you see virtual hands over your real ones** (Meta Interaction SDK's hand visual; with controllers, a hand wrapped around each controller). Why (Garrett, 28 Nov to 1 Dec 2026, after headset tests): virtual content is drawn over your real hands, since passthrough has no hand occlusion, so near the board you lose track of where your hands are. Box mittens were tried (28 Nov) and dropped because they looked bad.
- **Interaction system: Meta Interaction SDK** (Garrett, 1 Dec 2026), for hands *and* controllers, replacing XRI. Why: Meta's hand grabbing (pinch and palm grabs, hand poses that wrap around the object, grab points that line up with the hand) is noticeably better than XRI's for bare hands, which are the main input at the table; one system for both inputs avoids two interaction stacks fighting. Confirmed on the headset the same day: it fixed the grab problems seen with XRI. **Rig: Meta's own `OVRCameraRig` with the SDK's OVR interaction rig** (Garrett, 1 Dec 2026, after the headset test), not the SDK's Unity XR variant tried first, because the OVR rig draws real Quest controller models (the Unity XR rig only has empty placeholders, so controllers were invisible). A Unity XR Origin sits on the same rig so AR Foundation keeps working. **Passthrough comes only from Unity's AR Foundation** (`ARCameraManager`), not from Meta's `OVRPassthroughLayer`: two passthrough systems at once risk fighting over the passthrough layer (the AprilTag camera images used to come from Unity's camera subsystem too; since 3 Dec they come from Meta's Passthrough Camera Access, §3, which reads the camera without drawing passthrough). **Controllers** show Meta's default: the controller model with a virtual hand around it, grab with grip, ray for distance. Risk accepted: switched on feature-lock day.
- **Input: bare hands or controllers, switched freely.** Quest switches automatically when controllers are picked up or set down. Every giant action works with both: grab with a pinch (hands) or the grip button (controllers).
- Can grab and lift board pieces (roofs).
- **With bare hands, interaction is touch only** (Garrett, 28 Nov 2026; kept with Meta's SDK on 1 Dec): reach out and pinch or palm-grab the object itself. No rays, no grabbing from a distance, no poking. Why: the board should feel like a real object on the table (§2 goals), and touch-only grabbing is what makes it feel physical; a ray would also let a giant grab pieces across the table, in front of other players, by accident. Controllers keep their current interaction.
- Seen by tiny players as a large head and hands at true relative size. Giant hands are shown as hands whether they come from hand tracking or are driven by a held controller (how the controller-driven hand is posed is left to the builder).
- **Giant body for tiny players: a faceless store-display mannequin in the player's color, posed from the head and hands** (Garrett, 2 Dec 2026; Task 21). Why: a floating head and hands reads as a ghost from street level; a whole looming figure sells "a giant is standing at the table" and gives tiny players a body to look up at. Faceless and plain because the giant's real face and clothes aren't tracked, so any detail would be invented and could look wrong; a mannequin is a neutral stand-in that still reads as a person. Tinted with the player's palette color so tiny players can tell giants apart. Giants still see each other in passthrough, so only tiny players see it. **Arms reach for the tracked hands** (two-bone IK; elbows down, back and out; revised 3 Dec 2026: when the real hand is farther than the mannequin's arm reaches, the arm stretches so the hand is still exactly in the right place, and goes back to normal length once it can; an accurate hand matters more than true arm length because the hand is what grabs and points), **and its fingers follow the giant's real fingers** (revised 3 Dec 2026: each finger and the thumb curl by their own amount, measured from hand tracking or read from the controller's trigger, grip and thumb sensors; one number per finger rather than every joint, because that covers pointing, thumbs-up, counting and fists for 10 bytes per update) rather than floating hands, because disconnected hands on a full body look broken. **The hips stay at the giant's standing spot, off the table**, and the back bends toward the head, so a giant leaning over the board doesn't push the mannequin's legs up through the city. Model: generated with the MakeHuman Blender plugin (MPFB 2) because its output is CC0 (safe in this public repo) and comes rigged; free mannequin downloads were either not cleanly licensed for a public repo (Mixamo bans redistributing the raw files), unrigged, or too heavy for Quest.

### 5.5 Tiny mode (VR)
- Passthrough off; the headset's own copy of the board is scaled up by `S` around the player, who stands on it at human size (§4). The rig stays at real scale.
- **Input: controllers only.** Hand tracking is not used in tiny mode.
- **Locomotion:** joystick smooth movement with a comfort vignette and snap turn. No teleport (it makes the tiny avatar pop around the board, which looks wrong to giants).
  - **Speed, jumping and air steering (7 Dec, Garrett):** 5 m/s (was 2), a jump about 1.26 m high (Meta's Jump Force 5, was 2.5 = 0.32 m) and steps up to 0.5 m, and the stick steers while jumping or falling (Meta's locomotor ignores it off the ground). Why: Garrett's call; faster tiny players get around the 56 × 38 m city and can hop onto ledges, which suits hiding and running from a giant. All are comfort risks to check on the headset (Task 8 Step 4).
- Real walking moves you at human scale through the scaled-up city, so a step is one street-level step (about 1/S of the table). Players should still mostly stand still and use the joystick, since they can't see the real room.
- Seen by giants as a small, brightly colored avatar with a ground ring.

### 5.6 Shrinking and growing
- **Shrink:** while still in passthrough, the player picks up their controllers (if not already holding them), holds **A** on the right controller and points at a street: a laser and a small figure of themselves mark the spot, and letting go of A shrinks them there. *(Revised 2 Dec: the first version had players grab the 4.5 cm figure with the grip and set it down, but on the headset it was too hard to grab; pointing works from anywhere around the table, and hold-then-release means a stray press never shrinks anyone.)* The view swoops in to that spot (the swoop animation itself is a secondary goal; a fade is the fallback). Shrinking requires controllers, so a player can never end up blind without a way to move or get out.
- **Grow:** the player holds a controller button (held, not tapped, so it can't fire by accident; which button is left to the builder) and returns to wherever their real body is standing, back in passthrough. No re-alignment needed. They can keep the controllers or set them down and use their hands.
- **Safety:** shrinking makes you blind next to other people. Players step back from the table before shrinking (onboarding prompt says so; a teammate acts as spotter at the demo).

### 5.7 The experience: open, not decided
> ⚠️ **OPEN.** What visitors actually *do* on the board is not decided and is **not covered by the current implementation plan**. It will get its own design pass and plan once the platform (everything else in this document) works on headsets.

**Decision (Alan, 3 Dec 2026): one giant, everyone else tiny.** The game is presented as hide and seek with exactly **one giant** (the seeker, in MR at the table); every other player shrinks into the city and hides. Why: one seeker makes the roles instantly clear to a newcomer at the demo ("you're the giant, they hide"), matches the teaser video ("hide from the giants" / "what if you were tiny?") and the website, and gives the hiders a single looming figure to watch for. The website (`project-website/index.html`) and README describe it this way. **Not enforced in code yet:** the platform still allows any number of giants (open play below); for the demo the one-giant rule is run by the team. Enforcing it (e.g. a shrink veto through `ExperienceAllowsShrink` for the last giant) would need its own task. *To confirm with Garrett.*

**Catching (Alan, 7 Dec 2026; Task 24):** the giant catches a hider by **grabbing** them: closing a hand on the tiny avatar with a pinch or a fist (bare hands) or the grip or trigger (controllers), the same gestures that grab anything else on the board. The caught player sees "Caught!", feels a buzz, and grows back out to the table about 1.5 s later; the giant feels a buzz and sees "Caught!" over them. Why grabbing: it's the most natural thing for a giant to do with a tiny person, it needs no new button or teaching, and it makes the giant reach down into the city, where the hiders can see the hand coming. Rules that keep it fair: **only closing the hand counts** (sweeping a closed hand through a street catches nobody, so a giant can't just rake the city with a fist); a catch zone about 3 cm around the 3.8 cm figure (the "generous catch radius" in §7), because tiny avatars are hard to pinch exactly. *Revised 7 Dec 2026 (Alan, after the first headset test, Task 27): grabbing felt weak and missed too often, so:* a grab counts for 0.3 s after the hand closes (people close their hand just before it arrives); the hand counts as closed at 60% instead of 80%; with a controller the grab point is the front of the controller (between the virtual thumb and index tips), where players aim, not the virtual palm on the handle; a hider within reach flashes white, which teaches the catch zone without words; and **buildings and the street no longer block a grab** (the first version refused grabs whose line from the hider to the hand passed through a wall, floor, roof or the street: fingertips pinching a figure end up at or below the street, so it refused fair grabs, and it made hiders inside towers impossible to catch). The catch zone stays 3 cm (Alan's call: not bigger). Giants can now reach into towers; the pings say which tower to reach into. Why the caught player grows out: it's the leading candidate's rule below ("joins the seekers"), it gives an unmistakable result, and it reuses the existing grow path. Open question: with the one-giant rule above, caught players may be better as spectators than as extra giants. Rounds, timers, scores and who is giant are not built yet; every headset hears every catch (`TableTopAvatarSync.Caught`), so a round system can be added on top.

**Game (Alan, 7 Dec 2026; Task 25):** play is open (anyone shrinks and grows freely) until a giant **holds X for 1.5 s** to start a game; holding X again stops it. **Start countdown (Alan, 7 Dec 2026, Task 27):** a game opens with a 10 s countdown that everyone sees as big text in front of them ("Game starting in 7", a tick buzz each second; hiders read "Run and hide! The giant can't see you yet", giants "Hiders are hiding. No peeking!"), then "Game has started!" with a strong buzz. During the countdown everyone is already locked into their mode, **hiders are invisible to giants**, nobody can be caught and there are no pings. Why: the first version started seeking the instant X was held, so the giant could grab a hider before they moved and the start wasn't obvious to anyone; a shared countdown gives hiders a fair head start and makes the start a clear moment for everyone, including onlookers at the demo. A game starts only when someone is hiding. **While a game is on, everyone is locked into their mode:** giants can't shrink and hiders can't grow out, so the only way out for a hider is being caught (they grow out and then stay a giant, i.e. join the seekers, until the game ends). The game ends by itself when everyone has been caught ("the giant wins") or no giant is left, and every headset shows the result. Why a lock: without it a hider about to be caught could simply grow out, and a giant could shrink in to look around, which breaks hide and seek; locking makes the two roles stick for the whole game, which is what makes it a game. Why a held button: a single press could start or stop a game by accident in the middle of play. Why X: it's the giant's free button (A shrinks, B grows, Y opens alignment help, Menu starts manual alignment). **Safety exception (Claude's call, kept on purpose):** a hider can still leave by holding B for 5 s instead of 1 s. Tiny players are blind to the real room and at risk of motion sickness (§2 anti-goals, §5.6 "a tiny player can always get out"), so a hider who feels unwell must never depend on being found; 5 s is far too slow to use as an escape from a giant's hand. Not built yet: a timer (hiders win if any are left when it runs out), a hide phase, choosing who the giant is.

**"Last seen" pings (Alan, 7 Dec 2026; Task 26):** during a game, every 5 s the giant sees a tall beam in each hider's color where that hider was at that moment; it stays until the next ping. Hiders see a countdown to the next ping on their wrist and feel a light buzz when it goes out. Why: in the dense city a giant can lose track of everyone and the game stalls; a regular hint keeps the giant searching in the right area, while being already old when it's seen rewards hiders who move right after a ping. Why hiders get the countdown: so the hint is a fair, known rule rather than a surprise, and moving between pings becomes part of the hiding. Why a tall beam: a hider inside a tower or under a balcony can't be seen directly, and the beam has to be visible from wherever the giant stands. **Expected to change after playtesting:** the interval (`TableTopSettings.HiderPingSeconds`, 5 s) and whether giants still see hiders' live avatars during a game (`HideHidersFromGiants`, off: live avatars and pings; on: pings only).

**Baseline (planned): open play.** Anyone at the table can shrink in or grow out whenever they like, giants can lift roofs and (secondary goal) carry tiny players. This is a complete, demoable experience on its own and is what the platform delivers.

**Hooks the platform keeps for the experience:** a single "may this player shrink right now" check that an experience can veto, a way to force a player to grow out, and a way to find which tiny player is under a giant's hand.

**Leading candidate: hide and seek** (the direction discussed on 13 Nov; kept here for reference, not a commitment):
- **Hide phase (~20 s):** fog covers the board for giants; tiny players run and hide under roofs, in tunnels and arcades.
- **Seek phase (~90 s):** giants lean around the table, lift roofs, and **grab** a tiny player (pinch with a hand, or grip with a controller) to catch them. A caught player automatically grows out and joins the seekers.
- **Win:** if any hider is still free when the timer ends, the hiders win; otherwise the giants win.
- **Open questions:** how rounds start and who is on which side, whether players can switch scale mid-round, what happens when someone leaves, and whether rounds exist at all or play stays continuous and open-ended.

Other directions worth comparing in that design pass: co-op (giants help tiny players reach a goal), giants building or rearranging the city for tiny players to explore, or a continuous tag-style mode with no rounds.

### 5.8 The board
- One miniature city, 1.25 × 0.85 m since 3 Dec (it was a 60 cm graybox; the plan to use free low-poly assets such as Kenney City Kit was dropped for the generated model below).
- Plenty of cover, liftable roofs, tunnels and arcades, plus enough open street that tiny players can be seen when they move. This suits hide and seek but also works for open play and the other candidate experiences.
- **Graybox layout as built (19 Nov 2026, Alan; replaced by the city map on 3 Dec, code kept):** 3 × 3 blocks split by four streets; 8 enterable houses with liftable roofs, all the same red so giants learn "red = can lift"; a tunnel block and an arcade block on each axis; a fountain plaza; parked cars for cover; a low border wall whose collider is tall enough that tiny players can't leave the board.
- **New city map (Garrett, 3 Dec 2026; Task 23), on the board since 3 Dec.** A generated model replaces the plan to use a downloaded kit: `ArtSource/City/build_city.py` builds it in headless Blender with a fixed random seed, so it is still one fixed board (§2 non-goals), just one that can be regenerated after a change. What it is and why:
  - **Size 1.25 × 0.85 m** on the table (Garrett's call), about 56 × 38 m to a tiny player at S = 45. Bigger than the 60 cm graybox so there is room for a real downtown.
  - **20 towers of 3–6 floors, every floor exactly 0.10 m** (4.5 m to a tiny player), so towers are 0.3–0.6 m tall; plus 3 one-floor houses and one small plaza with trees. Mostly towers because the game is hide and seek: height gives tiny players floors to hide on and giants something to peer into.
  - **Straight, axis-aligned roads that aren't a square grid:** an avenue along the long side, one street crossing the whole board and one meeting the avenue from one side (a T junction). Buildings are grid-aligned but each block is cut into columns of random width and each column into rows of random depth, so their edges don't line up. A first version with slanted roads looked bad and left too much empty space (Garrett, 3 Dec). Roads 4.0 / 3.6 m wide (no cars, so they can be narrow), sidewalks 1.0 m, alleys between buildings 1.6–2.0 m (3.6–4.4 cm on the table): tight, so the city reads as dense, but still wide enough for a tiny player.
  - **Open window holes, no glass:** you see in and out of most floors, which is the point for both giants and hiders, and there is no transparency cost on Quest. Sills 1 m above the floor so tiny players can't walk out of a window.
  - **Windowless floors (7 Dec, Garrett):** each tower floor except the bottom one and floors with a bridge doorway has a 30% chance of being built with solid walls (no windows); seed 11 gives 26 of them. Why: Garrett's call. It breaks up the identical rows of windows, and a windowless floor is a place a giant can't see into, so hiders get some truly hidden rooms while most floors stay see-through. Bottom floors keep their windows and street door, and bridge floors keep theirs so the bridge doorway isn't the only opening.
  - **Stairs inside every tower:** a switchback stair in a back corner of each floor up to the next one, and on the top floor straight up onto the roof. Steps are 0.1875 m high at 37°, under Meta Locomotor's 0.3 m step and 50° slope limits, at any S from 40 to 50.
  - **Tiny players slide up the stairs (7 Dec, Garrett):** the steps you see have no collider; each flight has an invisible ramp through the step edges instead, so the Locomotor walks up a smooth 37° slope. Why: climbing the steps themselves felt like jumping onto every step (in an Editor test with Meta's character controller the body jolted up to 7.4 cm in a single frame at each step edge; on the ramp it rises a steady ~2 cm per frame, the same as walking up a slope). The ramp never sits below a step and at most one riser (0.19 m) above a tread, which nobody notices.
  - **Flat roofs (7 Dec, Garrett):** tower roofs are a flat slab with a 1 m parapet; the stairwell is open, so the stairs come straight up onto the roof (the stair hut that covered them is gone). The only opening is the strip over the top flight, from where the stairs arrive to the back wall (the landing beside it is roofed over, about 2 m above the landing), so the parapet closes two of its sides and one straight wall closes the third, as high (1 m) and as thick (0.25 m) as the parapet so it reads as part of it (Garrett, 7 Dec; it was a thin 1.1 m rail); the side the stairs arrive on stays open. An earlier version left the landing open too, which needed an L of rails; Garrett didn't like the L (7 Dec). Why: Garrett's call (7 Dec). Side effect: a giant looking down can now see into the top of each stairwell, and a tiny player coming up sees the roof straight away.
  - **Balconies (7 Dec, Garrett):** a wooden balcony per tower and pair of walls: a deck of six planks with gaps you can see through (about 2.7 mm on the table), resting on a triangle bracket at each end (post down the wall, arm under the deck, diagonal brace). It runs 0.4 m (city) short of each corner and sticks out 1.66 m (3.7 cm on the table), a little more than a window is wide; the deck top is 1 cm (on the table) above the floor's walking level (Garrett's call, 7 Dec). Why: Garrett's call; where they go is still open. How it's built: the towers' footprints differ, so one mesh can't fit every wall: each tower gets one for its front/back walls and one for its side walls, with the floor's origin, so placing one is just making it a child of a floor at zero position and rotation, and 180° turns it to the opposite wall. They are separate prefabs, not part of the city mesh, so they can be added one by one by hand (Implementation plan Task 23 Step 6e). **On the board:** 19 balconies on 16 towers, placed by hand by Garrett and then written into the board builder so every rebuild keeps them (Step 6f). Some face narrow alleys: Tower_15's floor-4 balcony reaches about 2 mm into Tower_13, and three others nearly touch the next tower; kept as placed (Garrett's call).
  - **Hand cutaway (7 Dec, Garrett; Task 28):** on a giant's headset, towers (walls, floors, stairs, balconies) and all roofs (tower and house) disappear inside a sphere centered 8 cm in front of each palm (along the hand's or controller's pointing direction), 14 cm radius by default, with the outer 3 cm fading out in a fine dot pattern (Garrett, after the first headset try: the hole centered on the palm sat too far back, and 7 cm was too small). As a hand nears a wall a small faded patch appears, then widens into a round hole about 28 cm across, so the giant sees the room and any hider inside. Why: windows only show a slice of each floor, and now that grabs reach through buildings (§5.7) the giant needs to see what the hand is reaching for. Choices: **only this giant's own view changes** (nothing networked, colliders unchanged, tiny players never see holes, so it can't break sync or let hiders fall through); **only towers, roofs and balconies**, where hiders go (house walls, bridges and streets stay solid); **a dithered fade instead of real transparency**, because blended transparency needs depth sorting and extra overdraw, costly on Quest; **shadows unchanged**, a cut wall still casts its whole shadow (Garrett's call: simpler, and the shade tiny players stand in doesn't flicker); **separate copies of the materials** on a copy of URP's Lit shader, so the original materials (shared with houses and bridges, e.g. brick) are untouched and the effect turns off by setting the radius to 0. Size, fade and offset are settings (`HandCutawayRadius`, `HandCutawayEdge`, `HandCutawayForward`). Still to check on a headset: how it feels and the frame-rate cost.
  - **Bridges:** six pairs of neighbouring towers have a doorway on a shared upper floor and a 1.8 m wide bridge with side panels across the alley, so hiders can move between towers without going down to the street.
  - **Each tower floor, each tower roof and each house roof is its own mesh**, so floors or roofs can be made liftable later. No detachable roofs for now (Garrett's call), so the red liftable roofs of the graybox (and Task 5 Part B's networked roofs) are not part of this map yet.
  - **On the board (3 Dec):** the square tag mat stays and the board overhangs it (§5.2). Tiny players can walk on every surface (streets, floors, stairs, bridges, roofs), but the shrink laser only lands you on a street or sidewalk, so a new tiny player always starts somewhere safe and visible. A tall invisible wall over the low border keeps tiny players on the board. No liftable roofs for now, so the board has none of the graybox's red roofs (Task 5's code is kept for when floors or roofs become liftable). Still to check on a headset: walking the stairs and bridges, and frame rate (Task 23).
- **Hidden until aligned:** the board isn't drawn (and has no colliders) until the headset has aligned to the tags, so it never appears on the floor at your feet while you're looking for the tags.
- **Roofs glide back** onto their house half a second after being let go, so the city stays intact for everyone (graybox roofs; the city has no liftable pieces yet).

### 5.9 Performance
- Target a steady frame rate on Quest 3S (72 Hz minimum, 90 Hz preferred).
- Camera on only during alignment; low-poly assets; baked lighting where possible.

### 5.10 Development testing and demo staffing (Claude's call)
- Not every test needs a room full of headsets: keep an Editor client working so one person can check sync alone (the Editor plus one headset build; in the Editor, `SimulatedTagSource` stands in for the camera and Quest Link stands in for a headset; the XR Device Simulator went away with XRI on 1 Dec).
- Print two copies of the AprilTag mat so each team member can test at home, including over Thanksgiving.
- At the demo, visitors play; team members run the experience, spot tiny players, and explain design decisions, filling in as players only when there aren't enough visitors. Plan for up to 6 live headsets for network and frame-rate budgets.

## 6. Feature tiers

**Required**
1. VelNet session with synced head and hand avatars at both scales.
2. AprilTag board alignment plus manual re-align fallback.
3. Miniature city with hiding spots and liftable roofs.
4. Giant mode: passthrough; grabbing board pieces and roofs with bare hands or controllers, switched freely.
5. Tiny mode: controllers, board scaled up around the player, joystick locomotion with comfort options, giant avatars visible.
6. Shrink (point at a street and let go of A) and grow (hold a controller button) at any time from any headset.
7. The experience on top of open play (§5.7): **open, planned separately.**
8. Stable frame rate; APK; README, website, video.

**Secondary goals**
- Shrink/grow swoop transition (passthrough fades out, view swoops into the board).
- Giant hand shadows sweeping over the city (warning cue and sense of scale).
- Readable tiny avatar: bright colors and ground ring.
- Late-joiner board state via `IPackState`.
- Several tiny players at once. *Most candidate experiences need this; treat as near-required.*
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
| Scope: ~13 days to feature lock (from 18 Nov), including Thanksgiving | Platform (open play on 4 headsets) working by about **25 Nov**, leaving time to design and build the experience |
| The experience is still undecided | Open play is demoable on its own; decide the experience as soon as the platform works on headsets |
| Motion sickness for tiny players | Vignette, snap turn, slow walking speed, no forced camera rotation |
| Blind tiny players at a busy table | Step back before shrinking; spotter at the demo |
| Objects a giant drops look like they fall too fast to tiny players (approach A) | Prefer hand-moved objects over falling physics |
| Giants can see everything from above | Lots of cover, roofs take effort to lift (and, if hide and seek is chosen, fog during the hide phase) |
| Tiny avatars hard to see or grab | Ground ring, bright colors, generous catch radius |
| Frame rate (passthrough + hands + shadows) | Camera only during alignment; low-poly; baked lighting |
| Demo-day network | Local server and router |
| Prior art (multi-scale MR/VR research, e.g. Piumsomboon et al. 2018; VR-giant games such as Davigo) | Be ready to explain what is different: one room, a real table, MR and VR together, free movement between scales |

## 8. Estimates

- **Time:** required ≈ 75–110 person-hours (AprilTag work is ≈ 6–10 h since detection already works); secondary goals ≈ +25–40 h. Fits required plus secondary by 1 Dec at 20–25 h per person per week; after 1 Dec, polish and bug fixes only.
- **Rubric (estimate):** about 82–92 total (purpose and experience 41–46, technical 15–18, demo 17–19, website and video 9–10). Originality about 8/10 within the class.

## 9. Left to the builder

- Exact value of `S` within 1:40–1:50 after on-headset testing.
- Code structure, class names, scene layout, which Meta Interaction SDK components to use (since 1 Dec; XRI and the MR template's assets were removed).
- How avatars are rendered (hand mesh vs simplified hands) and how hand poses are compressed for the network, as long as giant hands read clearly to tiny players and cast usable shadows.
- Network send rates and smoothing method.
- Tiny-mode movement speed, vignette strength, snap-turn angle (within comfort guidance above).
- Roof behavior after release (e.g. spring back into place vs stay where dropped).
- City layout and asset choice, within §5.8.
- Which controller button grows you out, and how long it must be held.
