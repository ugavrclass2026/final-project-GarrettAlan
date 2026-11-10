# Final Project — CSCI 4830/6830 Virtual Reality (Fall 2026)

> Source: <https://course-site.invalid/FinalProject/> (requires the class login). Pulled 10 Nov 2026.
> Appendix A summarizes the linked [Lecture 9 — Multiplayer](https://course-site.invalid/lecture9/) page as a starting point.

**A polished multiuser VR or MR application with a purpose, built by your team and shown at a public demonstration.**

## Key facts

| | |
|---|---|
| **Demo** | Tuesday 8 December, 12:00–3:00 pm, public (location TBA) |
| **Code due** | Thursday 10 December, 11:59 pm |
| **Weight** | 30% of the course grade |
| **Team size** | 2 or 3 (pairs preferred, no solo projects) |
| **Target headset** | Meta Quest 3 or 3S (lab headsets available) |

---

## Overview

> **Above all:** a polished application with a purpose, that people will find interesting to experience. Make something someone might actually want to buy, have or use.

Three objectives: **multiuser**, **integrative**, **interesting**. The more you go outside the box, the better. And you must be able to justify every decision you made.

- **Teams of 2 or 3.** Pairs preferred. No solo projects: a collaborative demo needs more than one person. Choose your own team.
- **Attendance counts.** Class from **10 to 19 November** is team work time. Attendance in those sessions directly affects your project grade.
- **Quest 3 or 3S** is the target headset. Lab headsets are available.
- **Use AI as much as you like.** Document how you prompted it, with examples.

---

## Objectives

Start from a purpose: who it is for, and why they would want it. VR, MR, or both.

### 1 · Multiuser
- **Several people, one experience.** On separate devices, at the same time, in the same room or apart, each affecting what the others see.
- **Any networking.** VelNet, your own server, or anything else that works.
- **Asymmetric is welcome** (a phone, a desktop, a different role) when the asymmetry makes it more interesting, *not* when it saves work.

### 2 · Integrative
Brings together what we covered, where it serves the purpose:
- avatars and embodiment
- virtual humans
- mixed reality and anchors
- interaction and locomotion
- physics
- cloud services

No checklist: use what the application needs.

### 3 · Interesting
- **Worth experiencing.** Elements that make people want to try it: something new in how people interact, or in how it uses the room or the body.
- **Not a copy.** It can't be just a re-creation of an app you might find in an app store.

### Justify every decision
You must explain why everything was done the way it was:
- VR or MR
- the devices
- the interaction and locomotion
- how people see each other
- the networking
- the look and sound
- what you left out

**Every team member** must be able to explain it, not only one. *"The AI did it that way" is not a reason.*

> **Starting points:** the class repo `MultiInteractionExample2026` and [lecture 9](https://course-site.invalid/lecture9/).
> One way to work with AI: build it single-player first, keeping in mind that it will be multiuser, then have the AI add the networking. AI can run several copies and check both sides; test on real devices early anyway.

---

## Timeline and deliverables

| When | What |
|---|---|
| **Tue 10 Nov** | **Team and website.** Team formed and its repository created with the class bot. Public project website up: a short description, photos, and a brief bio of each member. |
| **Tue 1 Dec** | **Advertisement video and scope lock.** A compelling ad video for your project on the website, and the description updated to the version you will demonstrate. **Features are locked from here.** |
| **Tue 8 Dec, 12:00–3:00 pm** | **Public demonstration**, in the final exam slot. Location TBA. The whole team is present for the whole session; projects are judged and open to the public. Rehearse on the devices and network you will use. |
| **Thu 10 Dec, 11:59 pm** | **Final code.** All code and assets pushed to the team repository, with the README complete. |

---

## Grading

| Criterion | Weight | What earns it |
|---|---|---|
| **Purpose and experience** | **50%** | A clear purpose, achieved; multiuser, integrative and interesting; something people would want to use. |
| **Technical quality and polish** | **20%** | Holds a comfortable frame rate; stable; free of major glitches; the network stays in sync. |
| **Demonstration** | **20%** | Works during the live session; you show its purpose to newcomers; every team member explains and justifies the design decisions. |
| **Website and video** | **10%** | A good advertisement: professional, up to date, and clear about what the project is and why it matters. |

> **Best project · extra credit:** An independent panel judges and ranks projects at the demonstration; the top projects receive extra credit. Judged on:
> - **Value** — what it is worth to someone
> - **Technical** — how challenging the system was to build
> - **Novelty** — how creative it is relative to the other projects

---

## Submission

- **Repository.** From the class bot: one teammate runs `/group create` with your team name and assignment `final-project`; the others run `/group join`. Everyone gets `final-project-<team name>`. Choose a name, not initials.
- **Website.** A public GitHub Pages site for the team, linked from the README.
- **Release.** An APK in GitHub Releases, and a build or URL for any other device.
- **README** must contain:
  - Team members
  - The purpose
  - How to run it (devices, how to join)
  - Links to the website, video and release
- **Design decisions, in the README.** The main choices you made and why, briefly.
- **AI usage, in the README.** The tools and models, roughly how much you prompted, what it got right quickly and what took many tries, with **three to five real prompts**. Not the whole history.

---

## Ideas

A few to start from. Your own concept is better: brainstorm with your team, and with AI. Whatever you pick, give it a purpose, and take it somewhere an existing app hasn't.

- Rehabilitation or exposure therapy
- Surgery or surgical planning
- A control center, or collaborative data visualization
- Architecture and urban planning
- Training on expensive lab equipment, or complex assembly
- Social interaction training
- Path planning for robots or drones
- Virtual sculpting or 3D painting together
- Recreating historical sites
- Dance or cinema choreography; spatial music
- Sports training, or a game built on one mechanic that feels good

---

## Graduate students · CSCI 6830

**Literature review, proposal and pilot** — in addition to the other requirements. A team with several graduate students submits one joint report.

- **Literature review.** Survey peer-reviewed research and related work in your area: key challenges, techniques and open opportunities. As `literature_review.md` in the repository.
- **Research proposal.** From the review: a clear research question, a method, and the contribution it would make. It can go in the same file.
- **A pilot of your measure.** Use the demonstration to try the proposal's measure (a questionnaire such as the Networked Minds social presence measure, or a behavioral or task measure) with **at least five visitors**, and report what you saw and what you would change. Participants by number, not name.

Required: a missing or unsatisfactory report costs **up to 20 points** of the graduate student's project score.

---

## Quick checklist

**By Tue 10 Nov**
- [ ] Team formed (2–3 people)
- [ ] Repo created via class bot (`/group create` / `/group join`, assignment `final-project`)
- [ ] Public GitHub Pages website: short description, photos, bio of each member
- [ ] Website linked from README

**10–19 Nov**
- [ ] Attend every in-class work session

**By Tue 1 Dec**
- [ ] Advertisement video on the website
- [ ] Website description updated to the demo version
- [ ] Scope locked — no new features after this

**Tue 8 Dec, 12–3 pm**
- [ ] Rehearsed on the actual devices and network
- [ ] Whole team present for the whole session
- [ ] Every member can explain and justify every design decision
- [ ] (Grad) Pilot measure run with ≥ 5 visitors

**By Thu 10 Dec, 11:59 pm**
- [ ] All code and assets pushed
- [ ] APK in Releases (+ build/URL for any other device)
- [ ] README: members, purpose, how to run/join, links (website, video, release)
- [ ] README: design decisions and why
- [ ] README: AI usage — tools/models, how much, what worked/what didn't, 3–5 real prompts
- [ ] (Grad) `literature_review.md` with review, proposal and pilot report

---

## Appendix A — Lecture 9 (Multiplayer) key reference

Summary of the lecture the assignment points to as a starting point.

### Concepts
- **Every player has a copy** of the world; messages keep copies close; every copy is out of date by the network delay.
- **TCP** = reliable, in order (a loss stalls what's behind it). **UDP** = each packet alone, losses stay lost, no stall. Home/campus routers block incoming connections, so clients connect out to a public server.
- **Who decides what's true:** authoritative server (Netcode for GameObjects, Fusion), relay with ownership (VelNet, Photon PUN, Normcore), or peer-to-peer. Relay is common in VR.
- **One owner per object:** the owner runs logic and sends state; others apply updates with physics off. Your avatar is yours (Ownership Locked); take ownership of shared things when you grab them.
- **Bandwidth:** head + 2 hands ≈ 84 B per update plus headers; relay output grows with players². Send less: lower rate, smaller numbers, only on change.
- **Hiding delay:** snap, smooth (glide to newest), interpolate (show the past), extrapolate (guess ahead).
- **Late joiners:** send a snapshot from the owner (`IPackState`) rather than replaying every event.
- **Grab fights:** both sides take it locally; fix by asking the owner via RPC.

### VelNet
- Lab's open-source relay (Rust). Rooms keyed by app name + room name; first in room is master client.
- **Public test server:** `velnet-server.invalid` port `5002`. Source: github.com/velaboratory/VelNetServerRust
- TCP for login/join/spawn/ownership/RPCs; UDP for poses and voice (falls back to TCP).
- **Run your own** on a Google Cloud VM:
  ```bash
  sudo apt-get update && sudo apt-get install -y docker.io
  sudo docker run -d --restart always --name velnet \
    -p 5000:5000 -p 5000:5000/udp velaboratory/velnet
  ```
  Open TCP + UDP 5000 in the VPC firewall; set VelNetManager Host = VM IP, Port = 5000.
- **Unity package:** `edu.uga.engr.vel.velnet` (in the class repo).
- **Four classes:** `VelNetManager` (one per scene), `VelNetPlayer` (one per person; one `isLocal`), `NetworkObject` (anything shared), `NetworkComponent` (your sync script). Built-ins: `SyncTransform`, `SyncRigidbody`, `VelVoicePlayer`.

```csharp
// Connect, join, spawn
[DefaultExecutionOrder(-100)]
public class NetworkSetup : MonoBehaviour {
    public string room = "class";
    public NetworkObject playerPrefab;
    void Awake() {
        VelNetManager.OnLoggedIn += () => VelNetManager.JoinRoom(room);
        VelNetManager.OnJoinedRoom += _ => VelNetManager.NetworkInstantiate(playerPrefab.name);
    }
}
```

- `IsMine` → owner sends; others receive. Read in the same order you wrote. `SendBytes(.., false)` = unreliable (fine for streams).
- Add your component to the NetworkObject's **Synced Components**. Prefabs must be in VelNetManager's **Prefabs** list on every build.
- **Shared/grabbable objects:** tick *Is Scene Object*; take ownership on grab; non-owners are kinematic. Network objects can't nest (one per root).
- **RPCs:** `SendRPC(nameof(Method), true)` runs a one-off event on every copy (sent as a method index — builds must match).
- **Voice:** `VelVoice` in scene (Opus 16 kHz), `VelVoicePlayer` on the player prefab → 3D AudioSource at the head. Avatars: send head + hands, IK rebuilds the body (lecture 6).
- Set **Internet Access: Require** in the Android build.

### Co-location (same room, same coordinates)
Send poses relative to a shared anchor: `anchor.InverseTransformPoint(p)` to send, `anchor.TransformPoint(p)` on receive.

| Method | Each user does | Needs |
|---|---|---|
| Drag the model until it lines up | Grab, move, turn | Nothing; slow, eye-judged |
| Touch known points (2+) | Controller touches | Marked points in the room |
| Marker (AprilTag, QR) | Look at the tag | Printed tag; camera access (lecture 8) |
| Shared spatial anchor | Nothing; host places it once | Same room, both scanned; vendor cloud |
| Shared room scan | Nothing | Host's room setup (Meta Space Sharing) |

- Single-object alignment: rotation error grows with distance (1° ≈ 1.7 cm at 1 m, 10 cm at 6 m).
- Two-point alignment: `Vector3 f = b - a; f.y = 0; shared.SetPositionAndRotation(a, Quaternion.LookRotation(f));` — spread the points apart.
- Quest shared spatial anchors need Enhanced Spatial Services, internet, Core SDK 71+; testers must be on your team or a release channel. Find nearby hosts with `OVRColocationSession`.

### When it breaks

| Symptom | Usual cause |
|---|---|
| Nobody else shows up | Different product name or room; firewall; Internet Access not set to Require |
| Spawn fails | Prefab missing from Prefabs on one build |
| Object never moves on others | Component not in Synced Components; not the owner |
| Fights / jitter on a held object | Both copies simulating: make non-owners kinematic |
| Scene objects duplicate | Spawned with NetworkInstantiate as well as placed |
| Garbage values | Read order ≠ write order |
| RPCs call the wrong method | Builds differ (RPCs are sent as a method index) |
| Your own avatar in your face | Hide renderers when IsMine |

Debug: enable VelNetManager Debug Messages; run two Editors on one machine (ParrelSync, or a build + the Editor).

### References
- VelNet server: github.com/velaboratory/VelNetServerRust
- VelNet for Unity: github.com/velaboratory/VelNetUnity
- Class demos: github.com/ugavrclass2026 (`MultiInteractionExample2026`, `MixedRealityExample2026`)
- Meta: Shared Spatial Anchors, Colocation Discovery, MR Utility Kit Space Sharing (developers.meta.com)
