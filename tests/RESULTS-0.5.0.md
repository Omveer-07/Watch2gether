# 0.5.0 local regression measurements

One Windows PC on loopback. The host and nine guest SignalR connections used
one embedded TLS server. Nine separate headless mpv processes decoded the
shared Data Saver clip through individual authenticated bridges. No screen
or speaker latency was measured. These are single-run observations.

| Metric | Observed |
|---|---:|
| Median of nine initial clock round trips | 5.18 ms |
| Host invocation through receipt of all nine playback snapshots | 4.82 ms |
| Nine HTTPS Range responses, including client setup and byte checks | 5,673,438 bytes in 50.5 ms |
| Spread of nine player positions normalized by monotonic sample time after about 2.5 s | 0.3 ms |

The 12-second synthetic 1280 x 720, 24 fps clip with mono audio was 12,021,437 bytes.
The 1080p ceiling did not upscale this source. Data Saver reduced this specific
encoded file size by 94.8%. Savings are content and codec dependent.

| Profile | Bytes | Preparation time |
|---|---:|---:|
| Data Saver | 630,382 | 0.89 s |
| 480p | 1,126,252 | 1.12 s |
| 720p | 3,376,124 | 1.50 s |
| 1080p | 3,405,450 | 1.51 s |

The suite also exercised a synthetic 180 ms delayed state, a simulated
buffer stall and authorized fallback request, seat rejection, grant rotation
and resume. Physical LAN, internet, real router traversal and nine separate
devices under load remain pending.

## Reproduce on Windows

Run at the repository root with .NET 10 and an encoding-capable mpv on PATH.

~~~powershell
New-Item -ItemType Directory -Force obj/peer-test
mpv.exe --no-config --o=./obj/peer-test/sample.mp4 --ovc=libx264 --of=mp4 --vf=format=yuv420p 'av://lavfi:testsrc=size=320x180:rate=24:duration=12'
mpv.exe --no-config --o=./obj/peer-test/motion.mp4 --ovc=libx264 --ovcopts=preset=ultrafast,crf=18 --of=mp4 --vf=format=yuv420p 'av://lavfi:testsrc2=size=1280x720:rate=24:duration=12'
mpv.exe --no-config --o=./obj/peer-test/motion-audio.mp4 --ovc=libx264 --ovcopts=preset=ultrafast,crf=18 --oac=aac --of=mp4 --audio-file=av://lavfi:sine=frequency=330:duration=12 -- obj/peer-test/motion.mp4
dotnet run --project tests/Peer -c Release -- obj/peer-test/sample.mp4 obj/peer-test/motion-audio.mp4
.\scripts\Test-Relay.ps1 -Playback
~~~
