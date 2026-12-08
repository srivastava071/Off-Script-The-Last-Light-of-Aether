# Phase 10 — LLM characters and Director: results

*2026-11-24 · Brain endpoints `/talk` and `/direct` · Unity `RadioChat`, `DirectorBrain`*

| A radio reply (Meera, after "Meera, follow me") | The Director's narration in Watch Mode |
|---|---|
| ![](images/phase10_radio_reply.jpg) | ![](images/phase10_director_narration.jpg) |

## 1. Characters choose and adapt through the LLM

Done in Phase 9 and kept: every AI explorer asks the Brain after anything that matters — including twists, failed
actions and new information — and picks among the options its rules allow. Phase 10 adds the player's words to that:
what you last said to an explorer is part of its Perception for two minutes.

## 2. Radio conversations

**Enter** opens the radio bar (*To: Kabir ▸ …*). Type anything; **Tab** changes who you talk to (or start with a name:
*"Meera, …"*); **Enter** sends, **Esc** cancels. The answer comes back as a radio subtitle in the explorer's voice,
grounded in what that explorer knows, and the explorer may act on it with **one** allowed action:

| Action | Meaning | When it's offered |
|---|---|---|
| `option:N` | switch to one of its rule options ("fix the bridge") | always (the options its rules allow now) |
| `goto:place` | go to one of the six places | Game Mode |
| `follow` / `wait` | follow you / hold position | Game Mode (Watch Mode has no player to follow) |
| `carry_on` | back to its own plan | always |

The action is checked twice: the Brain only accepts an action from the list it offered, and Unity applies it through the
same orders as the **O** menu. An answer with an action that isn't allowed is still spoken, but nothing happens; an
explorer can (and does) refuse. Without the Brain, simple orders still work locally (follow me · wait · go to … · carry on).

Live examples (Groq, Game Mode as Aria):

> **You:** Kabir, where are you and what are you carrying?
> **Kabir:** I'm moving across the island with my toolkit, the brass gear, and timber planks. I have everything I need to fix the bridge and the temple mechanism.
>
> **You:** Meera, can you swim to the chamber and grab the crystal for me?
> **Meera:** I'm not a swimmer, Aria, and that chamber is flooded. I'll scout for a hidden path to the temple instead. *(refused — no action)*
>
> **You:** Kabir, stop and wait right there. → **Kabir:** Understood, I am holding position here. *(order: wait — he stops)*
> **You:** Kabir, go fix the bridge now. → **Kabir:** Understood. I will head to the bridge and repair it. *(option: repair_bridge)*
> **You:** Meera, follow me. → **Meera:** Copy that, I'm on my way to the harbour. *(order: follow)*

## 3. The LLM Director (Watch Mode)

Every ~20 s, or 4 s after a big moment (min. 12 s apart), the Director is shown the story so far (beats, latest events,
where each explorer is and what they're doing) and picks: **stay** on the current explorer, **cut to** another (the sky
switch), or — only if *Settings → Director twists* is *Allowed* — **one twist** per run (a fallen tree / rockslide on a
route, or a wave washing the gear away). It narrates each choice in one line, shown as a lower third. When the Brain is
offline the old automatic cuts take over.

Live Watch run (×2): **The Light Returns** at 5:37; 11 Director decisions — e.g. *"Splinters fly as Kabir drives the
final, desperate wedge into the wood."*, *"Rising water laps at Aria's boots as she reaches for the crystal."* — cut from
Kabir to Aria at the chamber; it chose no twist although one was allowed. (One narration got ahead of events; the prompt
now says to describe only what is happening or has happened.)

## 4. Character voices (Sarvam AI)

Radio replies and the Director's narration are **spoken** with Sarvam AI text-to-speech (Bulbul v3, Indian English),
one voice per character: Aria *priya* (a little quick), Kabir *kabir* (measured), Meera *kavya* (calm), the narrator
*anand* (deeper). The Brain's `POST /speak` returns WAV audio (or 204 when voices are off); the game plays one line at a
time, drops lines that waited more than 12 s, gives teammates a light radio colour, and ducks the music while someone
speaks. Subtitles stay. **Settings → Voices:** *Off* · *Replies & narrator* (default) · *All radio*.

Credits: every line is cached in `brain/.cache/tts` (memory and disk) so a line is paid for once; a per-minute budget
(`VOICE_CHARS_PER_MINUTE`, default 1500) caps spending; lines are cut at a sentence end after 300 characters. The key is
`SARVAM_API_KEY` in `brain/.env` (git-ignored) and is never logged or returned. Without it the game shows subtitles only.

Verified live: all four voices returned 22 kHz WAV (~1.5 s to generate a 5 s line); in the game, Kabir's radio reply was
spoken and the music ducked from 0.38 to 0.17 while he spoke.

## Verified

| Test | Result |
|---|---|
| Brain tests | **60 passed** (7 for voices: Sarvam request shape, cache, budget, failures, /speak) (30 new: radio parsing and action checks, follow/wait only in Game Mode, reply limits, mock radio, Director parsing and choices, endpoint fallbacks) |
| Radio, live, Game Mode | Grounded answers; *wait*, *option* and *follow* orders change what the explorer does; an impossible request is refused |
| Director, live, Watch Mode | 11 decisions, cuts and narration, ending reached |
| Service load during the Director run | 50 LLM calls, 50 answered (Groq), ~0.5 s average, no failures, budget never hit |

## Controls added

`Enter` radio · `Tab` (in the radio bar) recipient · Settings: *AI teammates*, *Director twists (Watch Mode)* ·
`-directorTwists` command-line switch.

## Known limits

- Typed radio only; push-to-talk speech (DESIGN §6.2 "V") would need a speech-to-text component — left out.
- The Director doesn't change the music (the music already follows the storm and the flood).
- Replies take 0.5–1 s with Groq; with a slow provider the explorer answers a few seconds later (the game never waits).
