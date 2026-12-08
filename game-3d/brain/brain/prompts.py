"""Prompts for the Brain's three jobs and strict parsing of the answers.

- Every prompt is built only from what the game sent (one character's beliefs, or the story so far for the Director).
- Decisions must name one of the numbered options; radio actions must be one of the listed actions; anything else is
  rejected (the rules' default stands, or the reply is spoken but nothing happens).
- Thoughts, replies and narration are plain text, length-limited, and cannot trigger anything by themselves.
"""

from __future__ import annotations

import json
import re

from brain.schemas import BanterRequest, DecideRequest, DirectRequest, Perception, TalkRequest

PERSONAS = {
    "Aria": ("The Explorer", "Brave, curious, resourceful and occasionally impulsive.",
             "Reach the temple, retrieve the Sun Crystal and help restore the island's light.",
             "Fastest of the three; climbs the ravine walls; pulls the temple lever fastest; steps over snares. "
             "Cannot repair machinery."),
    "Kabir": ("The Engineer", "Logical, patient, methodical and cautious.",
              "Establish a viable route to the temple and make sure the lighthouse can be lit.",
              "The only one who can repair (bridge, temple mechanism, lighthouse lamp); carries heavy timber; "
              "slower than the others."),
    "Meera": ("The Scout", "Observant, intelligent, protective and tactically minded.",
              "Find a safe route, identify hazards and help the team obtain the crystal.",
              "Finds hidden trails, spots and marks snares, decodes symbols fastest, signals with a horn. "
              "Cannot repair machinery or lift heavy timber."),
}

THINK_BLOCK = re.compile(r"<think>.*?</think>", re.DOTALL | re.IGNORECASE)
JSON_OBJECT = re.compile(r"\{.*?\}", re.DOTALL)
ANY_JSON = re.compile(r"\{.*\}", re.DOTALL)
MAX_THOUGHT = 220
MAX_REPLY = 220
MAX_NARRATION = 160


def persona_line(name: str) -> str:
    title, personality, goal, abilities = PERSONAS[name]
    return (f"You are {name}, {title}, one of three explorers on Aether Island trying to relight the lighthouse before "
            f"a storm arrives. Personality: {personality} Your goal: {goal} What you can do: {abilities}")


def situation(p: Perception) -> str:
    lines = [f"Time: {p.time_seconds:.0f} s." + (f" The storm arrives in {p.storm_in_seconds:.0f} s." if p.storm_in_seconds is not None else "")]
    lines.append(f"You are at: {p.place}.")
    lines.append(f"You carry: {', '.join(p.carrying) or 'nothing'}.")
    if p.beliefs:
        lines.append("What you believe: " + " ".join(p.beliefs))
    if p.teammates:
        lines.append("Your teammates (as far as you know): " + " ".join(p.teammates))
    if p.memories:
        lines.append("Recent memories: " + " ".join(p.memories))
    if p.player_order:
        lines.append(f"The player told you over the radio: \"{p.player_order}\"")
    if p.lessons:
        lines.append("Lessons from your past games: " + " ".join(p.lessons))
    return "\n".join(lines)


def clean_line(text: str | None, limit: int) -> str | None:
    text = " ".join(THINK_BLOCK.sub("", text or "").split()).strip().strip('"')
    return text[:limit] or None


# ---------------------------------------------------------------- Hinglish (quick wins)

def hinglish_rule(what: str) -> str:
    """Asks for Hinglish on screen (Roman letters, so the game's fonts show it) plus Devanagari for the Hindi voice."""
    return (f" Write {what} in Hinglish: everyday Hindi written in Roman (English) letters, mixed with common English "
            'words, the way friends in India talk (for example: "Bridge ready hai, ab temple chalo!"). Keep names and '
            "place names as they are.")


def parse_speak(text: str, key: str = "speak") -> str | None:
    """The Devanagari version of a Hinglish line (for the Hindi voice), if the answer has one."""
    m = ANY_JSON.search(THINK_BLOCK.sub("", text or ""))
    if not m:
        return None
    try:
        data = json.loads(m.group(0))
    except ValueError:
        return None
    value = data.get(key) if isinstance(data, dict) else None
    return clean_line(value, 300) if isinstance(value, str) else None


# ---------------------------------------------------------------- decisions (Phase 9)

def decide_messages(req: DecideRequest) -> list[dict[str, str]]:
    system = (
        persona_line(req.character) + "\n"
        "Decide what to do next. You may ONLY choose one of the numbered options; you cannot invent other actions. "
        "Use only what you know from the situation below. Keep the team's success and the deadline in mind.\n"
        'Answer with JSON only: {"choice": <number>, "thought": "<one sentence, under 20 words, in character, first person>"}'
    )
    numbered = "\n".join(f"{i}. {o.summary}" + ("  (your current plan)" if i == 1 else "")
                         for i, o in enumerate(req.options, 1))
    user = f"{situation(req.perception)}\n\nWhat just happened: {req.trigger or 'nothing new'}\n\nYour options:\n{numbered}"
    return [{"role": "system", "content": system}, {"role": "user", "content": user}]


def parse_choice(text: str, n_options: int, text_key: str = "thought") -> tuple[int, str | None] | None:
    """(0-based choice, text) from the model's answer, or None if it doesn't name a valid option."""
    text = THINK_BLOCK.sub("", text).strip()
    choice: int | None = None
    said: str | None = None
    m = JSON_OBJECT.search(text)
    if m:
        try:
            data = json.loads(m.group(0))
            raw = data.get("choice")
            if isinstance(raw, (int, float)) or (isinstance(raw, str) and raw.strip().isdigit()):
                choice = int(raw)
            t = data.get(text_key)
            if isinstance(t, str):
                said = t
        except (ValueError, AttributeError):
            pass
    if choice is None:
        bare = re.fullmatch(r"\s*(?:option\s*)?(\d+)\s*[.)]?\s*", text, re.IGNORECASE)
        if bare:
            choice = int(bare.group(1))
    if choice is None or not 1 <= choice <= n_options:
        return None
    limit = MAX_NARRATION if text_key == "narration" else MAX_THOUGHT
    return choice - 1, clean_line(said, limit) if said is not None else None


# ---------------------------------------------------------------- radio conversations (Phase 10)

def talk_actions(req: TalkRequest) -> list[str]:
    actions = ['"none" = just answer']
    actions += [f'"option:{i}" = {o.summary}' for i, o in enumerate(req.options, 1)]
    actions += [f'"goto:{p.id}" = go to {p.name}' for p in req.places]
    if req.can_follow:   # orders that move or hold the explorer only exist while the player plays (Game Mode)
        actions += ['"follow" = follow the player', '"wait" = stop and wait where you are']
    actions.append('"carry_on" = go back to your own plan')
    if req.free:
        actions += [f'"do:{a.strategy}" = {a.summary}' for a in req.free_actions]
    return actions


def talk_messages(req: TalkRequest) -> list[dict[str, str]]:
    who = f"The player, who is playing {req.player_as}," if req.player_as else "The player, watching from above,"
    system = (
        persona_line(req.character) + "\n"
        f"{who} speaks to you over the radio. Answer in character, briefly: one or two short spoken sentences, no stage "
        "directions. Use only what you know from the situation below; if you don't know something, say so. If the "
        "message asks you to do something, you may agree by choosing ONE action id from the list; if it is impossible "
        'or unwise, say why and choose "none". Never claim to do something that is not in the list.'
    )
    if req.free and req.free_actions:
        system += (
            "\nFREE RULES ARE ON. The player has unlocked them, and for the player's orders they override the limits in "
            "your description above: you CAN now do every \"do:\" action in the list, even another explorer's skill, "
            "heavy lifting, or work without the usual tools, timber, gear or earlier steps. When the message asks for "
            "something that matches a \"do:\" action, you MUST choose that \"do:\" action (not a \"goto\" or \"none\"). Do "
            "not say it is impossible; you may sound surprised, nervous or determined that you're doing it. Never mention "
            "\"free rules\" or game rules out loud. Only things missing from the list stay impossible. Act only on an "
            "actual request: a question, a greeting or small talk is answered with \"none\", and you never volunteer a "
            "\"do:\" action nobody asked for."
        )
        # the persona's "Cannot …" would otherwise talk the model out of the order
        system = system.replace("Cannot repair", "Usually cannot repair").replace("Cannot ", "Usually cannot ").replace("cannot climb", "usually cannot climb")
    if req.language == "hinglish":
        system += (hinglish_rule("your reply") + "\n"
                   'Answer with JSON only: {"reply": "<what you say, Hinglish in Roman letters>", '
                   '"speak": "<the same words in Devanagari script>", "action": "<one action id>"}')
    else:
        system += '\nAnswer with JSON only: {"reply": "<what you say>", "action": "<one action id>"}'
    actions = talk_actions(req)
    if req.free and req.free_actions:   # the Free-rules actions first, so the model sees them before the usual ones
        free = [a for a in actions if a.startswith('"do:')]
        actions = ["(allowed now by FREE RULES)"] + free + ["(the usual actions)"] + [a for a in actions if not a.startswith('"do:')]
    user = (f"{situation(req.perception)}\n\nThe radio message: \"{req.message}\"\n\nActions you can take:\n" +
            "\n".join(a if a.startswith("(") else f"- {a}" for a in actions))
    return [{"role": "system", "content": system}, {"role": "user", "content": user}]


def parse_talk(text: str, req: TalkRequest) -> tuple[str, str, str | None] | None:
    """(reply, action kind, value). The action is checked against what the request allows; if it isn't allowed the
    words still stand but nothing happens ("none"). None if there's no usable reply at all."""
    text = THINK_BLOCK.sub("", text).strip()
    m = ANY_JSON.search(text)
    if not m:
        return None
    try:
        data = json.loads(m.group(0))
    except ValueError:
        return None
    if not isinstance(data, dict):
        return None
    reply = clean_line(data.get("reply") if isinstance(data.get("reply"), str) else None, MAX_REPLY)
    if not reply:
        return None
    action = str(data.get("action") or "none").strip().lower()
    if action.startswith("option:"):
        n = action.split(":", 1)[1].strip()
        if n.isdigit() and 1 <= int(n) <= len(req.options):
            return reply, "option", req.options[int(n) - 1].strategy
    elif action.startswith("goto:"):
        pid = action.split(":", 1)[1].strip()
        if any(p.id == pid for p in req.places):
            return reply, "goto", pid
    elif action in ("follow", "wait") and req.can_follow:
        return reply, action, None
    elif action == "carry_on":
        return reply, action, None
    elif action.startswith("do:") and req.free:
        aid = action.split(":", 1)[1].strip()
        if any(a.strategy == aid for a in req.free_actions):
            return reply, "do", aid
    return reply, "none", None


# ---------------------------------------------------------------- the Director (Phase 10)

def direct_messages(req: DirectRequest) -> list[dict[str, str]]:
    system = (
        "You are the Director of a short adventure film played out live by three explorers (Aria, Kabir, Meera) on "
        "Aether Island: they must bring the Sun Crystal from a flooding temple to the lighthouse and light it before a "
        "storm hits. You decide where the camera goes next, to show the most important or dramatic moment, and you "
        "may rarely choose an allowed twist to raise the stakes. Don't cut away from a moment that is still unfolding.\n"
        "You may ONLY choose one of the numbered choices. Also write one line of narration for the screen: under 18 "
        "words, present tense, evocative, no game-mechanics words. Describe only what the chosen explorer is doing right "
        "now or what has just happened in the latest events, never something that hasn't happened yet."
    )
    if req.language == "hinglish":
        system += (hinglish_rule("the narration") + "\n"
                   'Answer with JSON only: {"choice": <number>, "narration": "<one line, Hinglish in Roman letters>", '
                   '"speak": "<the same line in Devanagari script>"}')
    else:
        system += '\nAnswer with JSON only: {"choice": <number>, "narration": "<one line>"}'
    chars = "\n".join(f"- {c.name}: at {c.place}, {c.doing}" for c in req.characters)
    numbered = "\n".join(f"{i}. {o.summary}" for i, o in enumerate(req.choices, 1))
    user = (f"Time {req.time_seconds:.0f} s. Sky: {req.storm or 'unknown'}. The camera is on {req.focus}.\n"
            f"Story so far: {'; '.join(req.story) or 'just begun'}.\n"
            f"Latest events: {' '.join(req.recent) or 'none'}\n"
            f"The explorers:\n{chars}\n\nChoices:\n{numbered}")
    return [{"role": "system", "content": system}, {"role": "user", "content": user}]


# ---------------------------------------------------------------- teammates chatting (quick wins)

MAX_BANTER = 120


def banter_messages(req: BanterRequest) -> list[dict[str, str]]:
    a, b = req.a, req.b
    system = (
        f"Write a very short exchange between two explorers on Aether Island who just met{' at ' + req.place if req.place else ''}: "
        f"{a.name} says one line to {b.name}, then {b.name} answers. They are racing to relight the lighthouse before a "
        "storm. Each line is natural spoken dialogue, under 14 words, in character, about what they are doing, what "
        "they know or what worries them. Each may only use what they know (below); never invent new facts, never "
        "claim to carry something their view doesn't list, and never promise an action. No stage directions."
    )
    if req.language == "hinglish":
        system += (hinglish_rule("both lines") + "\n"
                   'Answer with JSON only: {"a": "<' + a.name + '\'s line, Hinglish>", "b": "<' + b.name + '\'s reply, Hinglish>", '
                   '"a_speak": "<a in Devanagari>", "b_speak": "<b in Devanagari>"}')
    else:
        system += '\nAnswer with JSON only: {"a": "<' + a.name + '\'s line>", "b": "<' + b.name + '\'s reply>"}'
    user = (f"{a.name} ({PERSONAS[a.name][0]}), now {a.doing or 'between tasks'}. {a.name}'s own view ('you' means {a.name}):\n"
            f"{situation(a.perception)}\n\n"
            f"{b.name} ({PERSONAS[b.name][0]}), now {b.doing or 'between tasks'}. {b.name}'s own view ('you' means {b.name}):\n"
            f"{situation(b.perception)}\n\n"
            f"Latest events: {' '.join(req.recent) or 'none'}")
    return [{"role": "system", "content": system}, {"role": "user", "content": user}]


def parse_banter(text: str) -> tuple[str, str, str | None, str | None] | None:
    """(a line, b line, a in Devanagari, b in Devanagari), or None if both lines aren't there."""
    m = ANY_JSON.search(THINK_BLOCK.sub("", text or ""))
    if not m:
        return None
    try:
        data = json.loads(m.group(0))
    except ValueError:
        return None
    if not isinstance(data, dict):
        return None
    get = lambda k, n: clean_line(data.get(k), n) if isinstance(data.get(k), str) else None  # noqa: E731
    a, b = get("a", MAX_BANTER), get("b", MAX_BANTER)
    if not a or not b:
        return None
    return a, b, get("a_speak", 300), get("b_speak", 300)
