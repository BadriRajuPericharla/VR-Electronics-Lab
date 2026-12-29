# Prompt: rewrite the Guided Experiment instruction copy (VR electronics lab)

Copy everything below the line into another AI chat.

---

You are writing on-screen instruction copy for a VR electronics lab teaching app
played on a Meta Quest headset. The copy is shown on an assistant panel AND read
aloud by a text-to-speech voice, so it must be short, natural spoken English.

## Context

The player stands at a virtual workbench with a breadboard, a shop panel and a
red delete bin, and builds a real circuit with VR controllers.

Guided Experiment 01 — "Light the LED safely".

The target series circuit:
5 V battery  ->  jumper wire 1  ->  330 ohm resistor  ->  (shared breadboard strip)
->  LED anode (longer leg)  |  LED cathode (shorter leg)  ->  jumper wire 2  ->  battery minus.

Parts needed:
- 5 V battery (shop category: Power)
- 330 ohm resistor (category: Passive)
- one LED, any colour (category: Active)
- 2 jumper wires (category: Wires)

## How the player interacts (use this to write correct instructions)

- Grab, move and drop parts with the controller trigger.
- Hold the trigger on a placed part for 1.5 seconds to pull it out.
- Scrap a part: carry it over the red delete bin and release the trigger.
- Open / close the shop: B button on the right controller, or Space on the keyboard.
- Shop flow: click category -> click component -> click value -> click Spawn.
  The next correct button glows amber. The shop closes after each Spawn.
- A breadboard "strip" is one row of 5 connected holes. Legs in the same strip
  are electrically connected.
- The battery switches itself on when placed on the board.
- The player can move freely around the bench once the experiment has started.

## The 5 steps shown on screen

0. Buy the 4 parts from the shop
1. Place the 5 V battery on the breadboard
2. Place the LED and the 330 ohm resistor
3. Connect the 2 jumper wires
4. Turn the battery on and check the LED

## What the panel shows

Every message has two parts:
- `instruction` — the MAIN line: one action, what to do RIGHT NOW.
- `detail` — a small supporting line: one short sentence of how or why.

Rewrite BOTH so they are short, plain and direct.

## Writing rules

- `instruction`: one action per line, ideally <= 8 words, sentence case,
  imperative ("Place the battery...", "Select Power."). No paragraphs.
- `detail`: one sentence, <= 15 words. Say how or why in plain words.
- Spoken text: write numbers and units the way a person says them
  ("5 volt", "330 ohm", "battery plus", "battery minus").
  Do not write symbols such as ->, ohm-sign, + or - in the main line
  (use the words "plus" / "minus").
- Use the same names everywhere: battery, LED, resistor, jumper wire, strip,
  shop, red delete bin, amber highlight.
- Calm teacher tone, second person. No exclamation marks. No "please".
- Never mention things that do not exist in this app (no menu names, no settings).
- Keep any placeholder in braces (for example {Category}, {V}, {R}) exactly as is.

## Messages to rewrite

IDs are for you to answer by. `{...}` are placeholders filled by the game.

### A. Shop open (step 0) — guided purchase order

| ID | Situation | Current main line (too long in places) |
|----|-----------|----------------------------------------|
| A1 | shop open, category not chosen | "Select {Category} on the left side of the shop." |
| A2 | category chosen, component not chosen | "Select {Component} from the component list." |
| A3 | wrong component selected | "That component is not needed. Select {Component} instead." |
| A4 | battery picked, wrong value | "Change the value to 5 volt." (if a wrong value is selected) / "Select 5 volt from the value list." |
| A5 | resistor picked, wrong value | "Change the value to 330 ohm." / "Select 330 ohm from the value list." |
| A6 | LED picked, no value yet | "Choose any LED value from the value list." |
| A7 | spawn battery | "Select Spawn to add the 5V battery." |
| A8 | spawn resistor | "Select Spawn to add the 330 ohm resistor." |
| A9 | spawn LED | "Select Spawn to add the LED." |
| A10 | spawn jumper wire | "Select Spawn to add the jumper wire." |
| A11 | all parts owned, shop still open | "We already have every part we need. Press B to close the shop and return to the breadboard." |

Detail-line ideas already in the game (rewrite them shorter):
category reason, component reason, "why wrong value" reason, "shop closes after Spawn".

### B. Shop closed, parts missing (step 0)

| ID | Situation | Current main line |
|----|-----------|-------------------|
| B1 | no battery yet | "Buy a 5v battery. Press B (right controller) or Space to open the shop." |
| B2 | battery done, no resistor | "Battery placed. Now buy a 330 ohm resistor: press B or Space." |
| B3 | resistor burned out | "The 330 ohm resistor is burned out. Open the shop with B or Space." |
| B4 | no LED yet | "Next, buy an LED: press B (right controller) or Space to open the shop." |
| B5 | LED burned out | "The LED is burned out. Open the shop with B or Space for a new LED." |
| B6 | 1 of 2 wires owned | "Buy 1 more jumper wire: press B or Space to open the shop." |
| B7 | no wires | "Buy 2 jumper wires: press B (right controller) or Space to open the shop." |

### C. Wrong part already on the bench (needs scrapping in the red delete bin)

| ID | Situation | Current main line |
|----|-----------|-------------------|
| C1 | battery is not 5 V | "Wrong part: the {V} battery is too strong and would destroy the LED. Scrap it in the red delete bin." |
| C2 | resistor is not 330 ohm | "Wrong part: the {R} resistor is not right for this circuit. Scrap it in the red delete bin and buy a 330 ohm resistor." |
| C3 | a capacitor is on the bench | "Wrong part: a capacitor is not used in this experiment. Scrap it in the red delete bin." |

Detail line for C: how to scrap (holding it now vs. pick it up, carry to the red
bin, release the trigger), then press B or Space to reopen the shop.

### D. Placing the battery (step 1)

| ID | Situation | Current main line |
|----|-----------|-------------------|
| D1 | battery in front of player, not placed | "Pick up the 5v battery in front of you and place it on a free flat strip of the breadboard." |
| D2 | battery held in hand | "Hold the 5v battery over a free flat strip on the breadboard until the preview turns green, then release the trigger." |

### E. Placing the LED and the resistor (step 2)

| ID | Situation | Current main line |
|----|-----------|-------------------|
| E1 | battery placed, nothing else | "The battery is in place. Pick up the LED in front of you and place it on the breadboard." |
| E2 | LED held | "Place the LED: put its two legs into two different free strips on the breadboard." |
| E3 | resistor already placed, LED not | "Pick up the LED and place it on the breadboard beside the 330 ohm resistor." (held: "Place the LED so one leg shares a strip with one resistor leg and the other leg goes into a different free strip.") |
| E4 | LED placed, resistor not | "Pick up the 330 ohm resistor in front of you and place it on the breadboard next to the LED." |
| E5 | resistor held | "Place the resistor: one leg shares a strip with one LED leg, the other goes into a different free strip." |

### F. Wiring (step 3) — errors and next actions

| ID | Situation | Current main line |
|----|-----------|-------------------|
| F1 | a leg not snapped | "Seat the LED, the 330 ohm resistor and the battery firmly." |
| F2 | both LED legs in one strip | "Move one LED leg to a different strip." |
| F3 | both resistor legs in one strip | "Move one resistor leg to a different strip." |
| F4 | LED and resistor share no strip | "Make the LED and the 330 ohm resistor share one strip." |
| F5 | LED and resistor share both strips | "Move one resistor leg to a free strip." |
| F6 | battery plus and minus in one strip | "Separate the two battery wires." |
| F7 | both jumpers on wrong ends | "Both jumpers are on the wrong ends." |
| F8 | battery plus jumper on wrong end | "The battery plus jumper is on the wrong end." |
| F9 | battery plus on the shared junction | "Battery plus is on the junction between resistor and LED." |
| F10 | battery plus jumper in wrong strip | "The battery plus jumper is in the wrong strip." |
| F11 | battery plus not connected | "Connect battery plus to {posTarget} with a jumper wire." |
| F12 | battery minus jumper on wrong end | "The battery minus jumper is on the wrong end." |
| F13 | battery minus on the shared junction | "Battery minus is on the junction between resistor and LED." |
| F14 | battery minus jumper in wrong strip | "The battery minus jumper is in the wrong strip." |
| F15 | battery minus not connected | "Connect battery minus to {negTarget} with the second jumper wire." |
| F16 | holding a wire, one end on battery terminal | "Plug the free end into the same strip as {targetDesc}." |
| F17 | holding a wire, one end in the right strip | "Plug the free end onto battery plus." (or minus) |
| F18 | half-attached wire, wrong strip | "Finish the jumper in the right strip." / "Finish the jumper on battery plus." |
| F19 | holding wire, both ends snapped, wrong | "Move one end off the battery." |
| F20 | battery plus already done (holding its wire) | "Battery plus is already connected." |
| F21 | battery minus already done (holding its wire) | "Battery minus is already connected." |
| F22 | wire end on the shared junction strip | "That strip is the junction between the LED and resistor." |
| F23 | wire's board end in wrong strip | "Move this jumper's breadboard end to the right strip." |
| F24 | jumper holding on battery, ends wrong | "This jumper on battery plus is in the wrong strip." |
| F25 | jumper not on any battery terminal | "Move this jumper to the right terminal." |

`{posTarget}` / `{negTarget}` are phrases like "the LED's anode (longer leg) or
the resistor's outer leg". Rewrite those phrases too: short and spoken-friendly.

### G. Power check (step 4)

| ID | Situation | Current main line |
|----|-----------|-------------------|
| G1 | battery off | "Switch the battery on: lift it off the breadboard and set it back down." |
| G2 | LED glowing (done) | "The LED is glowing safely. Experiment complete!" |
| G3 | resistor too high | "Replace the resistor with a 330 ohm resistor." |
| G4 | battery on, LED still off | "Check the circuit connections." |

### H. Warning popup + troubleshooting + outcome (shown by the controller)

| ID | Current text |
|----|--------------|
| H1 | Warning main line (overcurrent): "Warning: too much current will burn out the LED." / body: "About {current} mA would flow through this LED; its safe limit is {limit} mA. Click Troubleshoot for the exact fix steps, or Run Anyway to see what happens." |
| H2 | Warning main line (reversed LED): "Warning: the LED is connected backwards." / body: "The LED is backwards, so current cannot flow and it stays off. Click Troubleshoot for the exact fix steps, or Run Anyway to see what happens." |
| H3 | Popup titles: "LED will burn out" (HIGH RISK) / "LED is reversed" (MEDIUM RISK) |
| H4 | Troubleshoot (reversed LED): 3 long steps (pull the LED out holding the trigger 1.5 s, flip it so the longer leg is on the resistor side and the shorter leg on the battery minus side, push both legs back in) |
| H5 | Troubleshoot (overcurrent): 4 long steps (lift the battery off, check the wire-resistor-LED order, replace a wrong resistor, put the battery back) |
| H6 | Outcome (burned out): title "LED burned out" + a long body paragraph |
| H7 | Outcome (stayed off): title "LED stayed off" + a long body paragraph |
| H8 | Completion: overline "EXPERIMENT 01 COMPLETE", title "The LED is glowing safely", body "You built a safe circuit and completed the experiment." |

For H4-H7: rewrite as at most 3 very short lines (each <= 10 words), not a
sentence chain. The same text is read aloud.

## Output format

Return ONLY a Markdown table with exactly these columns, one row per ID
(include every ID above):

| ID | instruction | detail |

- `instruction` and `detail` must both be filled (detail can be empty for H3/H8 if
  no small line is needed).
- Keep the placeholders in braces exactly as written.
- Do not add new IDs. Do not merge or skip any ID.
