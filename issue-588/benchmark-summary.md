### Windows render benchmark

MSVC Release, 48 kHz, 512-frame blocks, 10 seconds of offline audio or instrument playback per run. Three interleaved runs per scenario, median shown. Click-on compares the default develop metronome with a 4/4 to 7/8 meter map. Each audio track has a WAV and reverb.

| Scenario | Develop CPU ms/audio s | PR CPU ms/audio s | Develop wall ms/audio s | PR wall ms/audio s |
| --- | ---: | ---: | ---: | ---: |
| 32 tracks, click off | 504.7 | 431.2 | 37 | 37.2 |
| 32 tracks, click on | 489.1 | 459.4 | 37.5 | 38.5 |
| 8 tracks, click off | 121.9 | 101.6 | 14.3 | 13.6 |
| 8 tracks, click on | 109.4 | 110.9 | 13.6 | 14.1 |

Machine: AMD Ryzen 9 7900X 12-Core Processor, Microsoft Windows 11 Pro.
Develop: 3bb3b16d83a6f51e9c36718634b2a6c6855f5c19. Feature: c7ee75b93a59ac9fe076dddd7b7ed1ec80d9f281.
