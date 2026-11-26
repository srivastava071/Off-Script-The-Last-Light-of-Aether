"""Settings for the Brain service, read from environment variables or OffScript3D/Brain/.env.

BRAIN_PROVIDER=mock (default) needs nothing. BRAIN_PROVIDER=live uses the free-tier OpenAI-compatible providers that
have a key, tried in BRAIN_PROVIDER_ORDER. API keys are only ever placed in request headers: never logged, never
returned by the API.
"""

from __future__ import annotations

import os
from dataclasses import dataclass, field
from pathlib import Path

BRAIN_ROOT = Path(__file__).resolve().parent.parent

# Free tiers that speak the OpenAI chat API (the same three the 2D game uses).
DEFAULTS = {
    "groq": ("https://api.groq.com/openai/v1", "qwen/qwen3.8-27b"),
    "gemini": ("https://generativelanguage.googleapis.com/v1beta/openai", "gemini-flash-lite-latest"),
    "openrouter": ("https://openrouter.ai/api/v1", "openrouter/free"),
}


@dataclass(frozen=True)
class ProviderConfig:
    name: str
    base_url: str
    model: str
    api_key: str = field(repr=False)          # never printed


@dataclass(frozen=True)
class Settings:
    provider: str = "mock"                    # "mock" or "live"
    providers: tuple[ProviderConfig, ...] = ()
    timeout_seconds: float = 8.0              # the game discards answers slower than its own limit anyway
    max_retries: int = 1
    max_calls_per_minute: int = 20            # shared budget protecting free-tier quotas
    host: str = "127.0.0.1"
    port: int = 8765
    # Phase 10b: character voices (Sarvam AI text-to-speech)
    sarvam_api_key: str = field(default="", repr=False)   # never printed
    sarvam_model: str = "bulbul:v3"
    voice_language: str = "en-IN"
    voice_chars_per_minute: int = 1500
    voice_speakers: tuple[tuple[str, str], ...] = ()       # (role, speaker) overrides, e.g. ("Aria", "simran")
    # Phase 11: the team journal (runs and lessons)
    data_dir: Path = BRAIN_ROOT / "data"

    @property
    def has_voice(self) -> bool:
        return bool(self.sarvam_api_key)

    @property
    def is_live(self) -> bool:
        return self.provider == "live" and bool(self.providers)

    @property
    def labels(self) -> list[str]:
        return [f"{p.name}:{p.model}" for p in self.providers]


def _read_env_file(path: Path) -> dict[str, str]:
    values: dict[str, str] = {}
    if not path.is_file():
        return values
    for line in path.read_text(encoding="utf-8").splitlines():
        line = line.strip()
        if not line or line.startswith("#") or "=" not in line:
            continue
        key, _, value = line.partition("=")
        values[key.strip()] = value.strip().strip('"').strip("'")
    return values


def load_settings(env: dict[str, str] | None = None, env_file: Path | None = None) -> Settings:
    """Environment variables win over the .env file."""
    merged = _read_env_file(env_file if env_file is not None else BRAIN_ROOT / ".env")
    merged.update(env if env is not None else os.environ)

    def get(name: str, default: str = "") -> str:
        return merged.get(name, default) or default

    order = [n.strip().lower() for n in get("BRAIN_PROVIDER_ORDER", "groq,gemini,openrouter").split(",") if n.strip()]
    providers = []
    for name in order:
        if name not in DEFAULTS:
            continue
        base, model = DEFAULTS[name]
        key = get(f"{name.upper()}_API_KEY")
        if key:
            providers.append(ProviderConfig(name=name, base_url=get(f"{name.upper()}_BASE_URL", base).rstrip("/"),
                                            model=get(f"{name.upper()}_MODEL", model), api_key=key))
    provider = get("BRAIN_PROVIDER", "mock").lower()
    if provider not in ("mock", "live"):
        provider = "mock"
    return Settings(
        provider=provider,
        providers=tuple(providers),
        timeout_seconds=float(get("BRAIN_TIMEOUT_SECONDS", "8")),
        max_retries=int(get("BRAIN_MAX_RETRIES", "1")),
        max_calls_per_minute=int(get("BRAIN_MAX_CALLS_PER_MINUTE", "20")),
        host=get("BRAIN_HOST", "127.0.0.1"),
        port=int(get("BRAIN_PORT", "8765")),
        data_dir=Path(get("BRAIN_DATA_DIR")) if get("BRAIN_DATA_DIR") else BRAIN_ROOT / "data",
        sarvam_api_key=get("SARVAM_API_KEY"),
        sarvam_model=get("SARVAM_MODEL", "bulbul:v3"),
        voice_language=get("VOICE_LANGUAGE", "en-IN"),
        voice_chars_per_minute=int(get("VOICE_CHARS_PER_MINUTE", "1500")),
        voice_speakers=tuple((role, get(f"VOICE_{role.upper()}")) for role in ("Aria", "Kabir", "Meera", "Narrator")
                             if get(f"VOICE_{role.upper()}")),
    )
