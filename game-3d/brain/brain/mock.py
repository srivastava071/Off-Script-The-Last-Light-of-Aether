"""The default provider: no network, no keys, instant and deterministic — but in character.

Each explorer leans toward what their personality cares about when the rules offer it; otherwise they keep the
rules' default plan. So a mock run still shows real choices in the Mind View, and tests are repeatable.
"""

from __future__ import annotations

from brain.schemas import DecideRequest

# (words in an option's summary that attract this character, why — in their own voice)
LEANINGS = {
    "Aria": [(("crystal",), "The crystal is what we came for. I'm fastest, so I should go."),
             (("temple", "lever"), "The temple is where this gets decided. I'll be there.")],
    "Kabir": [(("repair", "fit"), "Things that are broken won't fix themselves, and only I can do it."),
              (("timber", "gear"), "Get the parts first, then build. Rushing breaks things.")],
    "Meera": [(("snare", "trap"), "Nobody gets hurt on my watch. The snares come first."),
              (("horn", "signal", "tell"), "The others need to know what I found."),
              (("search", "hidden"), "There's always another way through. I'll find it.")],
}


def mock_decide(req: DecideRequest) -> tuple[int, str]:
    summaries = [o.summary.lower() for o in req.options]
    for words, why in LEANINGS[req.character]:
        for i, s in enumerate(summaries):
            if any(w in s for w in words):
                return i, why
    default = req.options[0].summary.rstrip(".")
    return 0, f"{default}: that's still the right next step."


# ---------------------------------------------------------------- Phase 10: radio (mock)

from brain.schemas import DirectRequest, TalkRequest  # noqa: E402

VOICE = {"Aria": ("On it!", "Not sure — I haven't seen that."), "Kabir": ("Understood.", "I can't say; I haven't seen it myself."),
         "Meera": ("Got it.", "I don't know that yet.")}
PLACE_WORDS = {"harbour": "harbour", "harbor": "harbour", "lighthouse": "lighthouse", "bridge": "bridge",
               "forest": "forest", "temple": "temple", "chamber": "chamber"}
TASK_WORDS = ("repair", "fix", "bridge", "gear", "timber", "snare", "trap", "decode", "symbol", "crystal", "lamp",
              "beacon", "horn", "signal", "trail", "lever", "search")


def mock_talk(req: TalkRequest) -> tuple[str, str, str | None]:
    msg = req.message.lower()
    yes, dunno = VOICE[req.character]
    plan = req.options[0].summary.lower().rstrip(".") if req.options else "keep going"
    if any(w in msg for w in ("carry on", "your plan", "own plan", "continue", "as you were")):
        return f"{yes} Back to my plan: {plan}.", "carry_on", None
    if any(w in msg for w in ("follow", "with me", "come here", "come to me")) and req.can_follow:
        return f"{yes} Right behind you.", "follow", None
    if any(w in msg for w in ("wait", "stop", "stay", "hold on", "hold position")) and req.can_follow:
        return f"{yes} I'll wait here.", "wait", None
    # a job that one of its allowed plans covers ("fix the bridge", "mark the snares")
    for o in req.options:
        s = o.summary.lower()
        if any(w in msg and w in s for w in TASK_WORDS):
            return f"{yes} I'll {s[0].lower() + s[1:]}.", "option", o.strategy
    # "go to the temple"
    if any(w in msg for w in ("go ", "head", "meet", "get to", "run to", "move to")):
        for word, pid in PLACE_WORDS.items():
            if word in msg and any(p.id == pid for p in req.places):
                name = next(p.name for p in req.places if p.id == pid)
                return f"{yes} Heading to the {name}.", "goto", pid
    p = req.perception
    if "where" in msg:
        return f"I'm at the {p.place}." if p.place and not p.place.startswith("travelling") else "On the move between places.", "none", None
    if any(w in msg for w in ("carrying", "have", "holding")):
        return f"I've got {', '.join(p.carrying)}." if p.carrying else "Nothing in my hands.", "none", None
    if any(w in msg for w in ("doing", "plan", "what are you", "what next", "status")):
        return f"Right now: {plan}.", "none", None
    if "?" in msg:
        return dunno, "none", None
    return f"Copy that. I'll {plan}.", "none", None


# ---------------------------------------------------------------- Phase 10: the Director (mock)

def mock_direct(req: DirectRequest) -> tuple[int, str]:
    """Follow whoever was in the latest event (if the camera isn't already on them); never chooses a twist."""
    choice = 0
    for event in reversed(req.recent):
        for c in ("Aria", "Kabir", "Meera"):
            if c in event and c != req.focus:
                for i, o in enumerate(req.choices):
                    if o.strategy == f"follow_{c}":
                        choice = i
                        break
                break
        else:
            continue
        break
    latest = req.recent[-1] if req.recent else ""
    if "]" in latest[:8]:
        latest = latest.split("]", 1)[1].strip()
    narration = latest[:150] if latest else "The storm gathers on the horizon while the three explorers work."
    return choice, narration


from brain.schemas import BanterRequest  # noqa: E402

# Lines for when no LLM is available: chosen from what the two explorers believe, so they never state a falsehood.
_BANTER = {
    "bridge": [("Is the bridge going to hold, Kabir?", "Give me the timber and it will."),
               ("We need that bridge fixed, fast.", "One plank at a time. It'll hold.")],
    "gate": [("That temple door won't open by itself.", "Gear, symbols, lever. We'll crack it."),
             ("Anyone figured out those symbols yet?", "Not yet, but we're close.")],
    "flood": [("The chamber is filling with water!", "Then we move. Now."),
              ("Hear that? The sea is coming in.", "Grab the crystal and run.")],
    "crystal": [("The crystal! Get it to the lighthouse.", "Already running. Cover me."),
                ("Careful with that crystal.", "I won't drop it, promise.")],
    "lamp": [("Is the lamp ready for the crystal?", "Not yet. The lamp still needs fixing."),
             ("The beacon is our only chance.", "Then let's not waste a second.")],
    "any": [("Storm's getting closer.", "Then we work faster."),
            ("Good to see you in one piece.", "Same to you. Keep going.")],
}


def mock_banter(req: BanterRequest) -> tuple[str, str]:
    beliefs = " ".join(req.a.perception.beliefs + req.b.perception.beliefs).lower()
    carrying = " ".join(req.a.perception.carrying + req.b.perception.carrying).lower()
    if "floods in" in beliefs:
        topic = "flood"
    elif "crystal" in carrying:
        topic = "crystal"
    elif "bridge over the ravine is broken" in beliefs:
        topic = "bridge"
    elif "temple door is shut" in beliefs:
        topic = "gate"
    elif "lamp is broken" in beliefs:
        topic = "lamp"
    else:
        topic = "any"
    pairs = _BANTER[topic]
    return pairs[int(req.a.perception.time_seconds // 30) % len(pairs)]
