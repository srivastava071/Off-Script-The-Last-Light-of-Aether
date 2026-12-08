"""What the game sends (a Perception and the options its rules allow) and what the Brain answers (an Intent).

The game only ever sends what one character believes — never the true world state — so the model cannot use
knowledge the character doesn't have. The Brain can only choose among the options; it cannot invent actions.
"""

from __future__ import annotations

from typing import Literal

from pydantic import BaseModel, Field, field_validator

CHARACTERS = ("Aria", "Kabir", "Meera")

# Language of spoken lines: "en" (Indian English) or "hinglish" (Hindi in Roman letters on screen, a Hindi voice).
Language = Literal["en", "hinglish"]


class Option(BaseModel):
    strategy: str = Field(min_length=1, max_length=64)      # e.g. "repair_bridge"
    summary: str = Field(min_length=1, max_length=200)      # e.g. "Repair the broken bridge"


class Perception(BaseModel):
    """One character's view of the world, in plain sentences the game builds from that character's beliefs."""
    place: str = Field(default="travelling", max_length=80)
    time_seconds: float = Field(default=0, ge=0)
    storm_in_seconds: float | None = Field(default=None, ge=0)
    carrying: list[str] = Field(default_factory=list, max_length=6)
    beliefs: list[str] = Field(default_factory=list, max_length=16)        # "The bridge is broken."
    teammates: list[str] = Field(default_factory=list, max_length=4)       # "Kabir is at the Broken Bridge, repairing it."
    memories: list[str] = Field(default_factory=list, max_length=8)        # most recent last
    player_order: str | None = Field(default=None, max_length=200)
    lessons: list[str] = Field(default_factory=list, max_length=4)        # kept lessons from past games (Phase 11)

    @field_validator("beliefs", "teammates", "memories", "carrying")
    @classmethod
    def _short_lines(cls, v: list[str]) -> list[str]:
        return [s[:240] for s in v]


class DecideRequest(BaseModel):
    character: Literal["Aria", "Kabir", "Meera"]
    trigger: str = Field(default="", max_length=240)                       # what just happened
    perception: Perception
    options: list[Option] = Field(min_length=1, max_length=8)              # options[0] is the rules' default
    run_id: str | None = Field(default=None, max_length=64)


class DecideResponse(BaseModel):
    choice: int                                                            # index into options
    strategy: str
    thought: str | None = None                                             # one sentence, in character
    source: Literal["llm", "mock", "fallback"]
    provider: str | None = None
    latency_ms: int = 0
    note: str | None = None                                                # why a fallback happened


class Health(BaseModel):
    status: Literal["ok"] = "ok"
    mode: Literal["mock", "live"]
    providers: list[str]
    stats: dict
    voice: str = "off"                                      # "sarvam:bulbul:v3" when character voices are on
    voice_stats: dict = Field(default_factory=dict)
    listen: str = "off"                                     # speech-to-text for the radio: "sarvam" / "groq" / "off"


class SpeakRequest(BaseModel):
    """A line to say out loud in a character's voice (radio replies, the Director's narration)."""
    role: Literal["Aria", "Kabir", "Meera", "Narrator"]
    text: str = Field(min_length=1, max_length=600)
    language: Literal["en-IN", "hi-IN"] = "en-IN"           # hi-IN: text is Devanagari, spoken by a Hindi voice


# ---------------------------------------------------------------- Phase 10: radio conversations

class Place(BaseModel):
    id: str = Field(min_length=1, max_length=32)
    name: str = Field(min_length=1, max_length=60)


class TalkRequest(BaseModel):
    """The player says something on the radio to one explorer."""
    character: Literal["Aria", "Kabir", "Meera"]           # who answers
    player_as: str = Field(default="", max_length=20)       # which explorer the player is playing ("" in Watch Mode)
    message: str = Field(min_length=1, max_length=240)
    perception: Perception
    options: list[Option] = Field(default_factory=list, max_length=8)   # plans the rules allow (an order may pick one)
    places: list[Place] = Field(default_factory=list, max_length=8)     # where it could be sent
    can_follow: bool = True                                 # "follow me" / "wait" exist only while the player plays (Game Mode)
    language: Language = "en"
    # Free rules (the player's setting): actions this explorer may do on the player's order even though the rules
    # normally say no (another explorer's skill, missing tools or steps). The game still checks place and "already done".
    free: bool = False
    free_actions: list[Option] = Field(default_factory=list, max_length=16)
    run_id: str | None = Field(default=None, max_length=64)


ActionKind = Literal["none", "option", "goto", "follow", "wait", "carry_on", "do"]


class TalkResponse(BaseModel):
    reply: str                                              # what the explorer says back (radio subtitle)
    speak: str | None = None                                # Hinglish only: the same words in Devanagari, for the voice
    action: ActionKind = "none"
    value: str | None = None                                # option strategy, or place id
    source: Literal["llm", "mock", "fallback"]
    provider: str | None = None
    latency_ms: int = 0
    note: str | None = None


# ---------------------------------------------------------------- Phase 10: the Director (Watch Mode)

class CharacterState(BaseModel):
    name: Literal["Aria", "Kabir", "Meera"]
    place: str = Field(max_length=80)
    doing: str = Field(max_length=160)


class DirectRequest(BaseModel):
    """The story so far; the Director picks the next camera move (or an allowed twist) and narrates it."""
    time_seconds: float = Field(ge=0)
    storm: str = Field(default="", max_length=40)           # sky phase, e.g. "Overcast"
    focus: Literal["Aria", "Kabir", "Meera"]                # who the camera follows now
    story: list[str] = Field(default_factory=list, max_length=12)    # beats reached so far
    recent: list[str] = Field(default_factory=list, max_length=10)   # latest events, most recent last
    characters: list[CharacterState] = Field(min_length=1, max_length=3)
    choices: list[Option] = Field(min_length=1, max_length=10)       # "stay", "follow_Kabir", "twist_coast_road", ...
    language: Language = "en"
    run_id: str | None = Field(default=None, max_length=64)


class DirectResponse(BaseModel):
    choice: int
    strategy: str
    narration: str | None = None                            # one line for the screen, like a film's narrator
    speak: str | None = None                                # Hinglish only: the narration in Devanagari, for the voice
    source: Literal["llm", "mock", "fallback"]
    provider: str | None = None
    latency_ms: int = 0
    note: str | None = None


# ---------------------------------------------------------------- quick wins: teammates chatting, voice input

class BanterSide(BaseModel):
    name: Literal["Aria", "Kabir", "Meera"]
    doing: str = Field(default="", max_length=160)
    perception: Perception


class BanterRequest(BaseModel):
    """Two explorers meet: each says one short line to the other, from what each of them knows."""
    place: str = Field(default="", max_length=80)
    a: BanterSide
    b: BanterSide
    recent: list[str] = Field(default_factory=list, max_length=8)
    language: Language = "en"

    @field_validator("b")
    @classmethod
    def _two_people(cls, v: BanterSide, info) -> BanterSide:
        a = info.data.get("a")
        if a is not None and a.name == v.name:
            raise ValueError("banter needs two different explorers")
        return v


class BanterResponse(BaseModel):
    a_line: str
    b_line: str
    a_speak: str | None = None                              # Hinglish only: Devanagari for the voice
    b_speak: str | None = None
    source: Literal["llm", "mock", "fallback"]
    provider: str | None = None
    latency_ms: int = 0


class ListenResponse(BaseModel):
    """What the player said into the microphone ("" when nothing was understood or speech-to-text is off)."""
    text: str = ""
    language: str | None = None
    source: Literal["sarvam", "groq", "off", "failed"] = "off"
    latency_ms: int = 0
