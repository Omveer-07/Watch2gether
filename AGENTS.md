# Watch2Gether — Project Instructions

## Project Overview

Watch2Gether is a terminal-based media player and remote movie-watching application.

The host selects a movie from their local computer, creates a watch room, and shares a unique room code with friends.

Friends install the Watch2Gether client and join using the room code without downloading the entire movie beforehand.

The application provides synchronized movie playback across connected devices.

## Finalized Technology Stack

- Language: C#
- Framework: .NET 10
- Terminal UI: Spectre.Console
- Media Player: mpv
- Real-time Communication: SignalR`
- Backend: ASP.NET Core Minimal API
- Version Control: Git and GitHub
- Development Environment: VS Code

## Development Levels

### Level 1 — Local Media Player

- Automatically locate the Downloads directory.
- Discover supported video files.
- Display available movies in an interactive terminal menu.
- Launch selected movies using mpv.
- Implement play, pause, seek, volume and stop controls.
- Communicate with mpv through IPC.
- Handle errors and missing dependencies.

### Level 2 — Watch Together

- Create a watch room.
- Generate a unique room code.
- Allow friends to join through their terminal client.
- Establish real-time communication using SignalR.
- Synchronize play, pause and seek operations.
- Handle playback drift and disconnected clients.
- Implement a suitable media-streaming mechanism.
- Handle room termination and connection errors.

## Important Architecture Constraints

- SignalR is for room communication and playback synchronization, not the primary video-streaming transport.
- Investigate HTTP streaming and network connectivity before implementing remote playback.
- The terminal provides the interface and controls, while mpv renders the video.
- Avoid unnecessary databases and infrastructure during initial development.
- Prioritize simplicity, performance and maintainability.
- Support authorized media sharing only.

## Developer Background

The developer is a B.Tech student with basic knowledge of C#, ASP.NET Core MVC and databases.

This project is intended to improve practical software development and system design knowledge.

## Development Instructions

- Complete the project in minimum reasonable time while maximizing learning.
- Work on one development level at a time.
- Explain new technical concepts before implementing them.
- Explain why a technology or architecture is selected.
- Avoid unnecessary design patterns and overengineering.
- Inspect existing files before making changes.
- Do not implement the entire project in one step.
- Verify each feature before moving forward.
- Use the master branch for solo development.
- Do not commit or push without permission.
- Discuss major architectural decisions before implementation.

## Current Priority

Start with Level 1: building a functional local media player.

Inspect the current workspace before deciding what has already been completed.