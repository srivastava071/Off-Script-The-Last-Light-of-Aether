<p align="center">
  <img src="docs/assets/icon.png" width="120" alt="Off Script icon: a lighthouse on a navy tile">
</p>

<h1 align="center">Off Script: The Last Light of Aether</h1>

<p align="center">
  A story game where the AI teammates think for themselves.<br>
  You give orders by radio, or let them play on their own. An LLM decides what each character does,
  but it can only choose actions the game's rules allow, so the story never breaks.
</p>

<p align="center">
  <img src="docs/assets/gameplay.jpg" width="80%" alt="3D game: three explorers on Aether Island at night">
</p>

---

## The idea

Most games give their characters a script. In **Off Script**, three explorers (Aria, Kabir and Meera) must relight
the lighthouse on Aether Island before the storm ends. Each one sees only what *they* know. Every few seconds the game
asks an LLM, *"you are Kabir, here is what you believe, here are the moves your rules allow: which one?"*. The LLM
picks one and says why in a single line.

Three rules keep it safe and playable:

| Rule | What it means |
|---|---|
| **Choose, don't invent** | The LLM must pick one of the numbered options. Anything else falls back to the rule-based choice. |
| **Grounded** | The prompt has only that character's own beliefs, never the whole world state. |
| **Never wait** | Every call has a timeout. The game keeps playing its rule plan and drops late answers, so it never freezes. |

The team also **learns**: every run is recorded, and a team journal turns long waits into lessons that the next run uses.

## Two versions

| | [2D web version](web-2d/) | [3D open-world version](game-3d/) |
|---|---|---|
| Built with | FastAPI + SQLite, React + TypeScript + Phaser | Unity 6 (URP, C#) + a Python "Brain" service |
| Play it | In the browser | Windows build (zip) |
| AI | Characters as LLM agents with memory and dialogue | LLM Brain picks from rule-checked options; learns between runs |

**What you can do in the 3D game**

- Walk the island, or **watch** the three explorers play on their own.
- **Talk by voice**: press the TALK button (Alt + click) and say *"Hey Kabir, fix the bridge"*. Only Kabir answers.
  English and Hinglish both work, and the characters reply with their own voices.
- **Free rules** (optional switch): your radio orders may bend the rules; a character can try a job they normally can't.
- **Mind View** shows what each character believes and why they chose an action.
- **Live dashboard** (press B): story progress, LLM questions over time, who has been in charge (rules, AI, lessons,
  or you), and what each character is doing and thinking right now.
- Teammates chat with each other; you get a score, stars and an ending timeline.

<p align="center">
  <img src="docs/assets/dashboard.jpg" width="49%" alt="Live dashboard with graphs and character cards">
  <img src="docs/assets/mind-view.jpg" width="49%" alt="Mind View showing a character's beliefs and AI thought">
</p>

## Repository layout

```
.
├── web-2d/                 2D web version
│   ├── backend/            FastAPI + SQLite: story engine, LLM agents, REST API, pytest tests
│   ├── frontend/           React + TypeScript + Phaser client, Vitest tests
│   └── README.md           setup, controls, API and configuration
├── game-3d/                3D open-world version
│   ├── unity/              Unity 6 project (Assets/_Project holds all our code and art)
│   ├── brain/              Python FastAPI "Brain": LLM decisions, talk, voice, learning journal, tests, evaluation
│   ├── docs/               design notes, phase reports, evaluation results
│   ├── art-source/         source files for textures and icons
│   └── README.md           how the 3D game and the Brain fit together
└── docs/                   project documents
    ├── reports/            monthly progress report, final capstone report, earlier progress reports
    ├── research/           research paper (IEEE format)
    ├── presentation/       team presentation (PowerPoint)
    ├── proposal/           capstone topic submission
    └── assets/             images used in this README
```

## Quick start

### Play the 3D game (Windows)

1. Unzip `OffScript3D_Windows.zip` (shared with the team) and run `OffScript3D.exe`.
2. The game works on its own: without the Brain, the explorers follow their rules.
3. For LLM teammates and voice, start the Brain (below) before starting the game.

### Run the Brain (Python 3.11+)

```powershell
cd game-3d/brain
pip install -r requirements.txt
python -m brain
```

It listens on `http://127.0.0.1:8765`. With no keys it runs in **mock** mode (offline, in character). For live LLMs,
copy `.env.example` to `.env` in `game-3d/brain/` and add free-tier keys (Groq, Gemini or OpenRouter; Sarvam AI for voice).
See [game-3d/brain/README.md](game-3d/brain/README.md).

### Open the 3D project in Unity

Add `game-3d/unity` in Unity Hub (Unity 6000.3) and open the `Island` scene (`Assets/_Project/Scenes`). Large files use Git LFS, so run
`git lfs pull` after cloning.

### Run the 2D web version

```powershell
cd web-2d/backend
python -m venv .venv
.venv/Scripts/python -m pip install -r requirements-dev.txt
.venv/Scripts/python -m uvicorn app.main:app --reload --port 8000
```

```powershell
cd web-2d/frontend
npm install
npm run dev
```

Open `http://localhost:5173`. Details are in [web-2d/README.md](web-2d/README.md).

## Results

Twelve recorded Watch Mode runs of the 3D game (all three explorers on their own):

| Condition | Runs | Endings | Median time | LLM decisions per run |
|---|---|---|---|---|
| Rules only | 3 | 3× The Light Returns | 5:57 | 0 |
| LLM Brain | 3 | 3× An Unexpected Route | 5:38 | 25.3 |
| Rules + learning | 6 | 5× The Light Returns, 1× An Unexpected Route | 5:57 | 0 |

Every run finished the story. With the LLM in charge the team found a different route each time, without ever
breaking a rule. Full results: [game-3d/docs/eval/EVALUATION.md](game-3d/docs/eval/EVALUATION.md).

**Tests:** 2D backend (pytest), 2D frontend (Vitest) and the Brain service (pytest) all pass; see each folder's README
for the commands.

## Documents

| Document | File |
|---|---|
| Monthly progress report (November 2026) | [docs/reports/Monthly-Progress-Report-November-2026.pdf](docs/reports/Monthly-Progress-Report-November-2026.pdf) |
| Final capstone report | [docs/reports/Final-Capstone-Report.pdf](docs/reports/Final-Capstone-Report.pdf) |
| Earlier progress reports | [docs/reports/earlier/](docs/reports/earlier/) |
| Research paper (IEEE format) | [docs/research/Research-Paper-IEEE.pdf](docs/research/Research-Paper-IEEE.pdf) |
| Team presentation | [docs/presentation/Off-Script-Team-Presentation.pptx](docs/presentation/Off-Script-Team-Presentation.pptx) |
| Capstone topic submission | [docs/proposal/Capstone-Topic-Submission.docx](docs/proposal/Capstone-Topic-Submission.docx) |

## Tech stack

- **Game:** Unity 6 (URP), C#, uGUI built in code
- **2D client:** React, TypeScript, Phaser, Vite, Vitest
- **Services:** Python, FastAPI, SQLite, pytest
- **LLMs (free tiers):** Groq, Google Gemini, OpenRouter, behind one OpenAI-compatible client with fallbacks
- **Voice:** Sarvam AI (speech to text and text to speech, English and Hinglish), Groq Whisper as backup

## Team

Capstone project, Lovely Professional University (CSE339), mentored by **Dr. Ravishankar**.
Smart India Hackathon problem statement SIH26195.

| Member | Role |
|---|---|
| Devansh Patel | Backend, API and project setup |
| Devesh Singh | Database and simulation loop |
| Himanshu Srivastava | LLM integration and character agents |
| Anurag Patel | Story design, goal tracking, adaptation logic and endings |
| Aniket Mondal | Map, user interface and player controls |
| Siddhank Kashyap | Memory, knowledge, dialogue, research and testing |

Third-party assets and their licences are listed in [game-3d/art-source/LICENSES.md](game-3d/art-source/LICENSES.md).
