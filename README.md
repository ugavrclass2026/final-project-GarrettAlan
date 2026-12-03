# Hide and Shrink

**Team GarrettAlan** · UGA CSCI 4830/6830 Virtual Reality, Fall 2026 · Meta Quest 3 / 3S

**Website:** https://alan-acosta1.github.io/Hide-and-Shrink/  
**Video:** [teaser on the website](https://alan-acosta1.github.io/Hide-and-Shrink/#video)  
**Release (APK):** coming soon, see [Releases](https://github.com/ugavrclass2026/final-project-GarrettAlan/releases)

[![Watch the teaser (34 s)](project-website/video/table-top-teaser.jpg)](https://alan-acosta1.github.io/Hide-and-Shrink/#video)

*Click the picture to watch the teaser on our website.*

## Team

- **Garrett**: role in the project
- **Alan**: role in the project

## Purpose

A miniature city sits on a real table, shared by everyone in the room. Players standing around the table are giants: they see the city in mixed reality (passthrough), lift roofs off the houses and look inside. Any player can shrink into the city and walk its streets at human size in VR, where the giants tower over them. A multiuser game of hide and seek between two scales. Who it's for, and why they'd want it: coming soon.

## How to run

- **Devices:** Meta Quest 3 / 3S, with the Touch controllers.
- **Install:** download the APK from Releases and sideload it (Meta Quest Developer Hub, SideQuest or `adb install`).
- **Table setup:** print the two AprilTags (family tagStandard41h12, IDs 0 and 1) 18 cm across, so the inner white square is 10 cm, and put them on opposite corners of the table.
- **Join a session:** start the app on every headset in the same room. The first time, allow the camera permission when the headset asks: the app needs it to find the tags. Each one joins the shared session automatically (VelNet, `velnet-server.invalid:5002`), finds the two tags with the passthrough camera and places the city on the table. If the camera can't find the tags, hold the left **Menu** button for 2 s and touch each tag with the right controller tip instead (press **Y** for help).
- **Controls:**
  - **Lift a roof:** grab it with your hand or a controller; it glides back when you let go.
  - **Shrink:** hold **A** on the right controller, point at a street (the laser turns green), let go.
  - **Move while tiny:** left stick to walk, right stick to snap-turn.
  - **Grow back:** hold **B** until the bar above your left controller fills.

## Design decisions

The main choices and why: VR or MR, devices, interaction and locomotion, how people see each other, networking, look and sound, and what we left out.

## AI usage

- **Tools and models:**
- **How much we prompted:**
- **What it got right quickly:**
- **What took many tries:**
- **Example prompts (3–5):**
  1.
  2.
  3.

## Website

The website's files are in [`project-website/`](project-website/) (`index.html`, with the teaser video in `video/`). This class repo is private, so the site is published from the separate public repository [alan-acosta1/Hide-and-Shrink](https://github.com/alan-acosta1/Hide-and-Shrink), which holds a copy of those files, with GitHub Pages set to *Deploy from a branch: main, / (root)*. To update the site: edit it in `project-website/`, copy `index.html` and `video/` into that repo, commit and push there.
