# Cyber Station

A railway station you design and run, and the crowd that has to get through it.

**[Play in your browser](https://olivernealdev.itch.io/cyber-station)** · [Read more on my site](https://oliverneal.dev/cyber-station.html)

<picture><source media="(prefers-reduced-motion: reduce)" srcset=".github/media/cyber-station.webp"><source type="image/avif" srcset=".github/media/cyber-station.avif"><img src=".github/media/cyber-station.webp" width="846" alt="Cyber Station as a model: a cyan train and a magenta one pulling in and out of a neon railway station, with ticket machines, kiosks, lamps and a crowd of passengers"></picture>

My final-year project, made alone in Unity in 2026. It scored 90 out of 100 and won Best Games Programming and Development Artefact at ExpoTees 2026.

## How it works

**Passengers choose by time.** Each one adds up the queue and the walk to each machine, both in seconds, so an empty machine further away can beat a near one with six people at it. One manager makes everyone’s decisions, ten times a second.

**The map is only rebuilt when the floor grows.** A full rebuild stops the game while it runs. So buildings cut their own shape out of the walkable map, and after the start the rebuild only happens when you buy more floor.

**A better station gets harder.** Six things are scored once a second: cleanliness, crowding, queues, service, decoration and choice. Their average is the star rating, and the star rating sets how full the trains run.

## Code to start with

- [How a passenger picks a ticket machine](Assets/Scripts/Managers/PassengerManager.cs#L2213-L2244) in `PassengerManager.cs`
- [How the map rebuilds without the crowd in the way](Assets/Scripts/NavMeshManager.cs#L42-L65) in `NavMeshManager.cs`
- [How a janitor gets the nearest job nobody has taken](Assets/Scripts/Coordinators/JanitorCoordinator.cs#L38-L65) in `JanitorCoordinator.cs`

## What I’d change

Progression, money and staff call each other in a loop, so none of the three can be understood on its own. That’s the part I’d undo first. The ratings are too kind, because the stars are a plain average: one score at zero still leaves four stars if the other five are full. And there are no tests.

## Opening it

Unity 6 (6000.6.7f1). The scene is `Assets/Scenes/MainStation.unity`. This is the `web` branch, the version that plays on [my site](https://oliverneal.dev/cyber-station.html): made for fingers as well as a mouse, and less than half the size. The build is `WebBuild.Run` in `Assets/Editor`. The original is on `main`.

Made by [Oliver Neal](https://oliverneal.dev).
