"""Speech to text for the radio: the player holds V, speaks, and the game sends the recording here.

- Sarvam AI (saaras:v4) first: Indian English, or Hindi written in Roman letters ("translit" mode) for Hinglish,
  so the game's fonts can show it. Character and place names are passed as key terms.
- Groq's hosted Whisper as a backup when there is no Sarvam key or Sarvam fails.
- ``transcribe`` never raises: no key, too long, over budget or an API error give an empty result.
Keys go only into request headers; they are never logged or returned.
"""

from __future__ import annotations

import json
import logging
import time
from collections import deque

import httpx

from brain.config import ProviderConfig

log = logging.getLogger("brain.listen")

SARVAM_STT_URL = "https://api.sarvam.ai/speech-to-text"
SARVAM_STT_MODEL = "saaras:v4"
GROQ_STT_MODEL = "whisper-large-v3-turbo"
MAX_BYTES = 1_500_000                 # about 45 s of 16 kHz mono audio; the game sends at most 12 s
KEY_TERMS = ["Aria", "Kabir", "Meera", "Sun Crystal", "lighthouse", "beacon", "temple", "bridge", "harbour",
             "forest", "chamber", "trail", "timber", "gear", "lever", "symbols"]


class Listener:
    def __init__(self, client: httpx.AsyncClient, *, sarvam_key: str = "", groq: ProviderConfig | None = None,
                 timeout: float = 10.0, per_minute: int = 12, clock=time.monotonic):
        self._client = client
        self._sarvam_key = sarvam_key
        self._groq = groq
        self.timeout = timeout
        self.per_minute = per_minute
        self._recent: deque[float] = deque()
        self._clock = clock
        self.stats = {"requests": 0, "sarvam": 0, "groq": 0, "failures": 0, "skipped_budget": 0}

    @property
    def label(self) -> str:
        return "sarvam" if self._sarvam_key else "groq" if self._groq else "off"

    def _take_budget(self) -> bool:
        now = self._clock()
        while self._recent and now - self._recent[0] >= 60:
            self._recent.popleft()
        if len(self._recent) >= self.per_minute:
            return False
        self._recent.append(now)
        return True

    async def transcribe(self, wav: bytes, hinglish: bool = False) -> tuple[str, str | None, str]:
        """(text, language code or None, source). Source is "sarvam", "groq", "off" or "failed"."""
        self.stats["requests"] += 1
        if self.label == "off":
            return "", None, "off"
        if not wav or len(wav) > MAX_BYTES or not wav.startswith(b"RIFF"):
            return "", None, "failed"
        if not self._take_budget():
            self.stats["skipped_budget"] += 1
            return "", None, "failed"
        if self._sarvam_key:
            got = await self._sarvam(wav, hinglish)
            if got is not None:
                self.stats["sarvam"] += 1
                return got[0], got[1], "sarvam"
        if self._groq is not None:
            got = await self._whisper(wav)
            if got is not None:
                self.stats["groq"] += 1
                return got, None, "groq"
        self.stats["failures"] += 1
        return "", None, "failed"

    async def _sarvam(self, wav: bytes, hinglish: bool) -> tuple[str, str | None] | None:
        data = {"model": SARVAM_STT_MODEL, "mode": "translit" if hinglish else "transcribe",
                "language_code": "unknown" if hinglish else "en-IN", "keyterms": json.dumps(KEY_TERMS)}
        try:
            r = await self._client.post(SARVAM_STT_URL, data=data, files={"file": ("speech.wav", wav, "audio/wav")},
                                        headers={"api-subscription-key": self._sarvam_key}, timeout=self.timeout)
        except httpx.HTTPError as e:
            log.warning("Sarvam speech-to-text failed: network error (%s)", type(e).__name__)
            return None
        if r.status_code >= 400:
            log.warning("Sarvam speech-to-text failed: HTTP %s", r.status_code)
            return None
        try:
            body = r.json()
            return " ".join(str(body.get("transcript") or "").split()), body.get("language_code")
        except ValueError:
            log.warning("Sarvam speech-to-text failed: malformed response")
            return None

    async def _whisper(self, wav: bytes) -> str | None:
        g = self._groq
        try:
            r = await self._client.post(f"{g.base_url}/audio/transcriptions", data={"model": GROQ_STT_MODEL},
                                        files={"file": ("speech.wav", wav, "audio/wav")},
                                        headers={"Authorization": f"Bearer {g.api_key}"}, timeout=self.timeout)
        except httpx.HTTPError as e:
            log.warning("Groq speech-to-text failed: network error (%s)", type(e).__name__)
            return None
        if r.status_code >= 400:
            log.warning("Groq speech-to-text failed: HTTP %s", r.status_code)
            return None
        try:
            return " ".join(str(r.json().get("text") or "").split())
        except ValueError:
            return None
