"""Character voices with Sarvam AI text-to-speech (Bulbul), for radio replies and the Director's narration.

- One voice per role (Aria, Kabir, Meera, the Narrator), Indian English (en-IN), WAV out.
- Every line is cached (memory + brain/.cache/tts) so it is synthesised and paid for once.
- A per-minute character budget protects credits; long lines are cut at a sentence end.
- ``speak`` never raises: no key, over budget, timeout or API error → None, and the game shows subtitles only.
The key goes only into the ``api-subscription-key`` header; it is never logged or returned.
"""

from __future__ import annotations

import base64
import hashlib
import logging
import re
import time
from collections import OrderedDict, deque
from dataclasses import dataclass, field
from pathlib import Path

import httpx

log = logging.getLogger("brain.voice")

SARVAM_URL = "https://api.sarvam.ai/text-to-speech"
MAX_CHARS = 300                       # a radio line, not a speech


@dataclass(frozen=True)
class Voice:
    speaker: str
    pace: float = 1.0


# Bulbul v3 speakers (docs.sarvam.ai): one that fits each character.
DEFAULT_VOICES = {
    "Aria": Voice("priya", 1.08),     # quick, bright: the impulsive explorer
    "Kabir": Voice("kabir", 0.94),    # measured: the careful engineer
    "Meera": Voice("kavya", 1.0),     # calm and clear: the scout
    "Narrator": Voice("anand", 0.9),  # the Director's narration
}


@dataclass
class VoiceStats:
    requests: int = 0
    synthesised: int = 0
    cache_hits: int = 0
    skipped_budget: int = 0
    failures: int = 0
    characters: int = 0
    last_error: str | None = None

    def as_dict(self) -> dict:
        return dict(self.__dict__)


def clip_text(text: str, limit: int = MAX_CHARS) -> str:
    """One clean line, cut at the last sentence end that fits."""
    text = " ".join(re.sub(r"<[^>]+>", "", text or "").split())
    if len(text) <= limit:
        return text
    cut = text[:limit]
    end = max(cut.rfind(". "), cut.rfind("! "), cut.rfind("? "))
    return cut[: end + 1] if end > limit // 3 else cut.rsplit(" ", 1)[0] + "…"


class SarvamVoice:
    def __init__(self, api_key: str, client: httpx.AsyncClient, *, model: str = "bulbul:v3", language: str = "en-IN",
                 voices: dict[str, Voice] | None = None, timeout: float = 12.0, chars_per_minute: int = 1500,
                 cache_dir: Path | None = None, clock=time.monotonic):
        self._key = api_key
        self._client = client
        self.model = model
        self.language = language
        self.voices = voices or DEFAULT_VOICES
        self.timeout = timeout
        self.chars_per_minute = chars_per_minute
        self.cache_dir = cache_dir
        self.stats = VoiceStats()
        self._memory: OrderedDict[str, bytes] = OrderedDict()
        self._spent: deque[tuple[float, int]] = deque()
        self._clock = clock
        if cache_dir is not None:
            cache_dir.mkdir(parents=True, exist_ok=True)

    @property
    def label(self) -> str:
        return f"sarvam:{self.model}"

    def _cache_key(self, role: str, text: str, language: str | None = None) -> str:
        v = self.voices[role]
        return hashlib.sha1(f"{self.model}|{language or self.language}|{v.speaker}|{v.pace}|{text}".encode()).hexdigest()

    def _from_cache(self, key: str) -> bytes | None:
        if key in self._memory:
            self._memory.move_to_end(key)
            return self._memory[key]
        if self.cache_dir is not None:
            f = self.cache_dir / f"{key}.wav"
            if f.is_file():
                data = f.read_bytes()
                self._remember(key, data)
                return data
        return None

    def _remember(self, key: str, data: bytes) -> None:
        self._memory[key] = data
        while len(self._memory) > 200:
            self._memory.popitem(last=False)

    def _take_budget(self, n: int) -> bool:
        now = self._clock()
        while self._spent and now - self._spent[0][0] >= 60:
            self._spent.popleft()
        if sum(c for _, c in self._spent) + n > self.chars_per_minute:
            return False
        self._spent.append((now, n))
        return True

    async def speak(self, role: str, text: str, language: str | None = None) -> bytes | None:
        """WAV bytes for this line in this role's voice, or None. language "hi-IN" speaks Devanagari text in Hindi."""
        self.stats.requests += 1
        if role not in self.voices:
            return None
        text = clip_text(text)
        if not text:
            return None
        key = self._cache_key(role, text, language)
        cached = self._from_cache(key)
        if cached is not None:
            self.stats.cache_hits += 1
            return cached
        if not self._take_budget(len(text)):
            self.stats.skipped_budget += 1
            return None
        v = self.voices[role]
        body = {"text": text, "language_code": language or self.language, "model": self.model, "speaker": v.speaker,
                "pace": v.pace, "output_audio_codec": "wav", "speech_sample_rate": 22050}
        try:
            r = await self._client.post(SARVAM_URL, json=body, headers={"api-subscription-key": self._key},
                                        timeout=self.timeout)
        except httpx.HTTPError as e:
            return self._fail(f"network error ({type(e).__name__})")
        if r.status_code >= 400:
            return self._fail(f"HTTP {r.status_code}")
        try:
            data = base64.b64decode(r.json()["audios"][0])
        except (ValueError, KeyError, IndexError, TypeError):
            return self._fail("malformed response")
        if not data.startswith(b"RIFF"):
            return self._fail("not a WAV file")
        self.stats.synthesised += 1
        self.stats.characters += len(text)
        self._remember(key, data)
        if self.cache_dir is not None:
            try:
                (self.cache_dir / f"{key}.wav").write_bytes(data)
            except OSError:
                pass
        return data

    def _fail(self, why: str) -> None:
        self.stats.failures += 1
        self.stats.last_error = why
        log.warning("Sarvam TTS failed: %s", why)
        return None
