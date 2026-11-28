# Off Script 3D — Brain service

A small local web service that lets an LLM decide what the AI explorers do. The game sends one explorer's
**Perception** (only what *that character* believes) and the **options its rules allow right now**; the Brain answers
with the option the character chooses and a one-line thought. It can choose; it cannot invent actions.

## Run it

```
cd OffScript3D/Brain
python -m brain              # or double-click start_brain.bat
```

It listens on `http://127.0.0.1:8765`. Then start the game: the pause menu and the map say
*"AI teammates: LLM Brain (…)"*. Without the service the explorers simply follow their rules.

Needs Python 3.11+ with `fastapi`, `uvicorn`, `httpx`, `pydantic` (`pip install -r requirements.txt`).

## Mock or live

| `BRAIN_PROVIDER` | |
|---|---|
| `mock` (default) | No network, no keys. Instant, deterministic, in character (Kabir leans to repairs, Meera to safety, Aria to the crystal) |
| `live` | Free-tier OpenAI-compatible providers that have a key, tried in `BRAIN_PROVIDER_ORDER` (Groq → Gemini → OpenRouter) |

Settings go in `OffScript3D/Brain/.env` (git-ignored; see `.env.example`). Keys are only sent in request headers and
never logged or returned.

## Safety rules

- **Grounded:** the prompt contains only the Perception the game sent — the character's own beliefs, not the world.
- **Choose, don't invent:** the answer must name one of the numbered options; anything else → the rules' default.
- **Never blocks the game:** every call has a timeout and limited retries; a per-minute budget (default 20) protects
  free quotas; on any failure the answer is the rules' default (`"source": "fallback"`). The game also keeps playing
  its rule-based plan while it waits, drops late answers, and re-checks the choice is still allowed before acting.

## API

`POST /decide`

```json
{ "character": "Meera", "trigger": "Kabir repaired the Main Bridge.",
  "perception": { "place": "Whispering Forest", "time_seconds": 140, "storm_in_seconds": 460,
                  "carrying": [], "beliefs": ["…"], "teammates": ["…"], "memories": ["…"] },
  "options": [ {"strategy": "mark_traps", "summary": "Mark the snares on the hidden trail"},
               {"strategy": "decode_symbols", "summary": "Decode the symbols on the temple door"} ] }
```
→ `{"choice": 0, "strategy": "mark_traps", "thought": "…", "source": "llm", "provider": "groq:…", "latency_ms": 597}`

`POST /talk` — the player's radio message to one explorer → `{"reply": "…", "action": "none|option|goto|follow|wait|carry_on", "value": …}`
(the action must be one the request offered; otherwise the reply is kept and the action is "none").

`POST /direct` — Watch Mode: the story so far and the Director's allowed choices → `{"strategy": "follow_Kabir", "narration": "…"}`.

`POST /speak` — `{"role": "Kabir", "text": "…"}` → WAV audio in that character's voice (Sarvam AI Bulbul), or 204 when voices
are off. Needs `SARVAM_API_KEY` in `.env`; lines are cached in `.cache/tts` and limited by `VOICE_CHARS_PER_MINUTE`.
`"language": "hi-IN"` speaks Devanagari text with a Hindi voice.

`POST /listen?lang=en|hinglish` — a WAV recording in the body (the player holding V) → `{"text": "…", "source": "sarvam"}`.
Sarvam speech-to-text (`saaras:v4`; Hinglish comes back in Roman letters), Groq Whisper as the backup, at most 12 a minute.

`POST /banter` — two explorers who just met, each with its own Perception → `{"a_line": "…", "b_line": "…"}`. Lines come
only from what each one believes; without an LLM, built-in lines chosen by the story's state.

Hinglish: `/talk`, `/direct` and `/banter` take `"language": "hinglish"`. Subtitles come back in Roman letters (the game's
fonts can show them) with a `speak` twin in Devanagari for the Hindi voice.

`POST /runs` — a finished run's record (sent by the game) → stored in `data/runs/`, the tested lesson judged, new lessons found.
`GET /journal` — recent runs and lessons · `GET /journal/plan?test=1` — lessons for the next run · `DELETE /journal` — start fresh.

`GET /health` → mode, providers, call statistics, voice.

## Evaluation

```
python eval/run_batch.py --runs 3 --learning-runs 6   # plays Watch runs in the background (no window)
python eval/report.py                                 # charts + ../Docs/eval/EVALUATION.md
```

## Tests

```
cd OffScript3D/Brain
python -m pytest -q          # 69 tests, no network
```
