# Running a benchmark

A benchmark tells how fast your device draws the game. Link follows a recorded walk by himself, always the same one, while the game measures every
frame. At the end you see your FPS, what takes the most time, and which settings to change for 30, 60, 90, 120 or 144 FPS.

You touch nothing while it plays. Your own game waits and comes back as it was, none of your saves is touched, and nothing is sent anywhere.

## Running one

1. Open the options, then **SYSTEM**, **Benchmark**.
2. Choose one in the list. Triforge's own come first, then those of your mods under each mod's name, then **Your own**.
3. Choose how it is played (below). As it opens is right for a first time.
4. Choose **Start**. Leave the game's window in front, and plug the device in if it has a battery.
5. The results open by themselves.

**Back** (`Esc`) stops it at any time.

| Choice | |
|---|---|
| **Picture quality** | **Mine** is your own settings. **Fast**, **Balanced** and **Beautiful** try a ready picture; your settings are not changed. |
| **Frame rate** | **Unlimited** draws as many frames as the device can: use it to compare two settings or two devices. **As I play** keeps your FPS limit and VSync, to see if they are held. |
| **Passes** | How many times it is played. Three make a surer result than one. |
| **Weigh each setting** | After the last pass, a few moments are drawn with each effect on, then off, to tell what it costs by itself. Your mods' settings too, those their makers chose. It takes a minute or two more, and the settings advised are more exact. |

The first seconds are a warm-up and are not measured. Neither is what loading could slow down: each time a section begins, the picture stays for a
moment, then half a second is played before the frames count again.

## Reading the results

Start with the **1% low**, more than with the average: it is how the game runs in its slowest moments, those you feel.

### Results

| | |
|---|---|
| **Average FPS** | Frames a second over the whole benchmark. |
| **1% low** | The average of the slowest hundredth of the frames, in FPS. Close to the average: the game is smooth. Far under it: it stutters. |
| **0.1% low** | The same for the slowest thousandth. One long frame is enough to bring it down. |
| **Stutters** | Frames that took more than two and a half times the median, and at least 8 ms more. |
| **Game speed** | 100% is right. Under it, the device does not keep up and the game itself slows down. |

The graph is the time of each frame: low and flat is good, a spike is a stutter. Under it is each section, with what held it back: the processor, the graphics
card or your FPS limit. The last run played the same way is beside the figures.

If it says that **Link left the recorded path**, another version of the game or of a mod played the walk differently. Do not compare these figures with others.

### Render weight

Every step of a frame, the heaviest first, with the time the processor and the graphics card spent on it, in milliseconds. A frame has 16.7 ms at 60 FPS, 8.3 at
120, 6.9 at 144. Under HD water, the lights and the atmosphere, each of their settings has its own line: reflections, caustics, cloud shadows, soft shadows...
One that is not listed cost too little to be measured in this benchmark.

Not every device tells the graphics card's times. That column is then empty.

### Settings

Choose a frame rate with Left and Right. Under each one:

| | |
|---|---|
| **Held** | The 1% low reaches it, within 3%: the slowest moments are smooth too. |
| **With changes** | It should be held if you change the settings listed. |
| **Out of reach** | No settings are enough on this device. Those listed still make it smoother. |

The list says what to change and about how much each saves. **Try these settings** plays the benchmark again with them, so that you see what they really give.
**Nothing is changed until you choose Keep these settings.**

### Mods

What each mod takes in a frame, and what the mods measured of themselves. If one takes much, look for its settings under Render weight and Settings.

### Details

Everything else, with your device. **Copy** puts the results on the clipboard, to paste where you are asked for them.

## Afterwards

- **Past results**, on the benchmark's page, keeps every run. The files are in the profile's `benchmarks/results` folder: a `.json` with everything, and a `.csv` with
  the time of every frame.
- To compare two settings, change one thing at a time and play it the same way: same window, same picture, same mods, **Unlimited**.
- You can [make a benchmark](Benchmarks#1-record-the-playthrough) of your own from what you just played. It is listed under **Your own**.
