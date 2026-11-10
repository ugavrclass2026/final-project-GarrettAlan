# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## What this repo is

The team repository for the UGA CSCI 4830/6830 (Virtual Reality, Fall 2026) final project: a polished, **multiuser** VR/MR application with a clear purpose, targeting **Meta Quest 3 / 3S**, shown at a public demo on **Tue 8 Dec 2026**. Final code is due **Thu 10 Dec 2026, 11:59 pm**. Features lock on **Tue 1 Dec 2026**.

**Current state:** no Unity project has been created yet. The repo holds only `README.md` and reference docs. Once a Unity project exists, update this file with its Unity version, render pipeline, key scenes, and build steps.

## Reference docs (read these before designing or implementing)

- `AgentReference/FinalProjectAssignment.md`: the full assignment (requirements, grading, submission rules, timeline). Appendix A summarizes Lecture 9: VelNet networking, ownership, co-location, and a "when it breaks" troubleshooting table.
- `AgentReference/VelChatAgentReference.md`: the lab's AI service (`https://velchat-server.invalid`, Socket.IO 4) for virtual-person chat, speech in/out, image/3D model generation, and JSON command mode, with Unity and WebXR client code.

The course site pages these came from need a class login. Never commit those credentials: this repo is public (it backs the team's GitHub Pages site).

## Expected stack (from course materials)

- **Networking:** VelNet (`edu.uga.engr.vel.velnet`, from the scoped registry `https://vel-registry.invalid`, scope `edu.uga`). Public test server is `velnet-server.invalid:5002`. VelNet is a relay with per-object ownership: the owner simulates and sends state, and non-owners stay kinematic and apply updates. Networked prefabs must be in VelNetManager's Prefabs list on every build. RPCs are sent as method indices, so all builds must match.
- **Starting point:** the class repo `MultiInteractionExample2026` (github.com/ugavrclass2026). Its suggested workflow is to build single-player first with multiuser in mind, then add networking.
- **AI service (optional):** VelChat via SocketIOUnity. Send one request at a time and wait for `ai_full_response_done`. Never send requests from `Update()`.
- **Quest builds:** Player Settings → Internet Access = **Require**.

## Requirements that affect how to work here

- **Justify design decisions.** Every team member must be able to explain why each choice was made (VR vs MR, devices, interaction/locomotion, avatars, networking, look/sound, what was left out). "The AI did it that way" is not accepted, so when proposing or making a design choice, state the reasoning explicitly.
- **AI usage gets documented in the README:** the tools and models used, roughly how much prompting, what worked quickly versus what took many tries, and 3–5 real prompts. Point out prompts or exchanges worth recording when they come up.
- **The README must end up with:** team members, purpose, how to run and join (devices), links to the website, video, and APK release, plus the design-decisions and AI-usage sections.
- **Release:** an APK in GitHub Releases, plus a build or URL for any non-Quest device.
- **Grading weights:** purpose and experience 50%, technical quality (frame rate, stability, network sync) 20%, live demo 20%, website and video 10%. Prioritize a stable, in-sync, comfortable experience over adding features.
