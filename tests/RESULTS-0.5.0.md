# Playback measurements for 0.5.0

We ran one host and nine guests on the same Windows PC. Each guest used
its own SignalR connection, media token, loopback bridge and headless mpv
process. All nine players decoded the same Data Saver file.

## What we measured

| Measurement | One local run |
| --- | ---: |
| Median initial round trip for the nine clock probes | 5.18 ms |
| Time from the host update to all nine guests receiving it | 4.82 ms |
| Nine HTTPS Range reads, including client setup and byte comparisons | 5,673,438 bytes in 50.5 ms |
| Difference between the earliest and latest adjusted player positions | 0.3 ms |

After about 2.5 seconds, the test read each player's position and adjusted
for the time at which it took each sample. The 0.3 ms result describes
those readings. It doesn't measure when frames appeared on a screen or
when sound reached a speaker.

## Encoding the sample

The generated clip was 12 seconds long, 1280 x 720 at 24 fps, with mono
audio. The original file was 12,021,437 bytes. The 1080p profile kept the
720p source resolution. A different codec or scene can change both the
output size and the time needed to encode it.

| Profile | Bytes | Preparation time |
|---|---:|---:|
| Data Saver | 630,382 | 0.89 s |
| 480p | 1,126,252 | 1.12 s |
| 720p | 3,376,124 | 1.50 s |
| 1080p | 3,405,450 | 1.51 s |

The tests also delayed a state update by 180 ms, simulated a buffering
stall, requested the fallback file and checked that a reconnecting guest
received a new token. The room refused an eleventh participant.

We haven't verified these results on separate PCs, over the internet or
through a physical router. Use the [two-PC checklist](../LAN-TEST.md)
to check a real network.

## Reproduce on Windows

Run at the repository root with .NET 10 and an encoding-capable mpv on PATH.

```powershell
New-Item -ItemType Directory -Force obj/peer-test
mpv.exe --no-config --o=./obj/peer-test/sample.mp4 --ovc=libx264 --of=mp4 --vf=format=yuv420p 'av://lavfi:testsrc=size=320x180:rate=24:duration=12'
mpv.exe --no-config --o=./obj/peer-test/motion.mp4 --ovc=libx264 --ovcopts=preset=ultrafast,crf=18 --of=mp4 --vf=format=yuv420p 'av://lavfi:testsrc2=size=1280x720:rate=24:duration=12'
mpv.exe --no-config --o=./obj/peer-test/motion-audio.mp4 --ovc=libx264 --ovcopts=preset=ultrafast,crf=18 --oac=aac --of=mp4 --audio-file=av://lavfi:sine=frequency=330:duration=12 -- obj/peer-test/motion.mp4
dotnet run --project tests/Peer -c Release -- obj/peer-test/sample.mp4 obj/peer-test/motion-audio.mp4
.\scripts\Test-Relay.ps1 -Playback
```
